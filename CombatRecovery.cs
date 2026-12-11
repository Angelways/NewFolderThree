using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Runtime;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using BattleNpcSubKind = Dalamud.Game.ClientState.Objects.Enums.BattleNpcSubKind;
using GameActionType = FFXIVClientStructs.FFXIV.Client.Game.ActionType;
using ActionRow = Lumina.Excel.Sheets.Action;

namespace NewFolderThree;

internal sealed partial class CombatRecovery : IDisposable
{
    private const uint MachinistJobId = 31;
    private const uint SummonerJobId = 27;
    private const uint BlackMageJobId = 25;
    private const uint SplitShotId = 2866;
    private const uint HeatedSplitShotId = 7411;
    // Action sheet cooldown group 58 is zero-based in ActionManager.
    private const int GlobalRecastGroup = 57;
    private const int ConfirmationTimeoutMilliseconds = 5_000;
    private const int HistoryLimit = 100;

    private readonly IClientState clientState;
    private readonly ICondition conditions;
    private readonly IObjectTable objects;
    private readonly ITargetManager targets;
    private readonly IDataManager gameData;
    private readonly Hook<ActionEffectHandler.Delegates.Receive> effectHook;
    private readonly ConcurrentQueue<ObservedAction> effects = new();
    private readonly CombatTimer timer = new();
    private readonly BossPullTimer bossPull = new();
    private readonly List<CastEntry> history = [];

    private bool monitoringEnabled;
    private bool wasFsdActive;
    private bool testRequested;
    private uint observedPlayerId;
    private uint territoryId;
    private uint? lastGcdSequence;
    private PendingCast? pendingCast;
    private int castsConfirmed;
    private string monitorStatus = "已停止";
    private string castStatus = "尚未嘗試施放";

    public unsafe CombatRecovery(
        IClientState clientState,
        ICondition conditions,
        IObjectTable objects,
        ITargetManager targets,
        IDataManager gameData,
        IGameInteropProvider interop)
    {
        this.clientState = clientState;
        this.conditions = conditions;
        this.objects = objects;
        this.targets = targets;
        this.gameData = gameData;

        effectHook = interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(
            ActionEffectHandler.Addresses.Receive.Value, ReceiveActionEffect);
        try
        {
            effectHook.Enable();
        }
        catch
        {
            effectHook.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        Volatile.Write(ref observedPlayerId, 0);
        effectHook.Dispose();
    }

    private unsafe void ReceiveActionEffect(
        uint sourceId,
        Character* source,
        Vector3* position,
        ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* targetEffects,
        GameObjectId* targetIds)
    {
        try
        {
            if (sourceId != 0 && sourceId == Volatile.Read(ref observedPlayerId) &&
                header != null && header->ActionType == (byte)GameActionType.Action)
            {
                effects.Enqueue(new ObservedAction(
                    sourceId, header->ActionId, header->SourceSequence,
                    header->GlobalSequence, header->AnimationTargetId.Id, Environment.TickCount64));
            }
        }
        finally
        {
            effectHook.Original(sourceId, source, position, header, targetEffects, targetIds);
        }
    }

    public unsafe void Update(bool fsdActive, bool canRecover, bool canPullBoss,
        bool connected, in DeepDungeonStateSnapshot duty)
    {
        var now = Environment.TickCount64;
        if (fsdActive != wasFsdActive)
            monitoringEnabled = fsdActive;
        wasFsdActive = fsdActive;

        var player = connected && clientState.IsLoggedIn ? objects.LocalPlayer : null;
        var playerId = monitoringEnabled || testRequested || pendingCast.HasValue ? player?.EntityId ?? 0 : 0;
        var currentTerritory = clientState.TerritoryType;
        if (currentTerritory != territoryId || playerId != Volatile.Read(ref observedPlayerId))
        {
            Volatile.Write(ref observedPlayerId, playerId);
            territoryId = currentTerritory;
            timer.UpdateCombat(false, now);
            lastGcdSequence = null;
            pendingCast = null;
            effects.Clear();
        }

        var manager = player != null ? ActionManager.Instance() : null;
        var restriction = GetRestriction(player);
        if (fsdActive && !canRecover && restriction == null)
            restriction = "等待 FSD 允許輸出";
        var inCombat = conditions[ConditionFlag.InCombat];
        timer.UpdateCombat(monitoringEnabled && restriction == null && inCombat, now);
        bossPull.Update(fsdActive && connected, duty, inCombat, now);

        while (effects.TryDequeue(out var effect))
        {
            if (effect.PlayerId == playerId && manager != null)
                ProcessEffect(manager, effect);
        }

        if (pendingCast is { } pending && now >= pending.ConfirmBy)
        {
            pendingCast = null;
            castStatus = $"{CastOrigin(pending.IsTest)}未收到{SkillName(pending.ActionId)}的生效確認";
        }

        monitorStatus = !monitoringEnabled ? "已停止"
            : restriction ?? (inCombat ? "戰鬥中" : "等待進入戰鬥");

        if (testRequested)
        {
            testRequested = false;
            if (pendingCast == null)
            {
                if (timer.CanAttempt(now))
                    timer.Attempted(now);
                TryCast(now, true, player, manager, restriction);
            }
            return;
        }

        if (pendingCast == null && timer.CanAttempt(now))
        {
            timer.Attempted(now);
            TryCast(now, false, player, manager, restriction);
        }
        else if (monitoringEnabled && canPullBoss && !inCombat && restriction == null &&
            player != null && manager != null && pendingCast == null && bossPull.CanAttempt(now))
        {
            bossPull.Attempted(now);
            TryCast(now, false, player, manager, null, isBossPull: true);
        }
    }

    private string? GetRestriction(IPlayerCharacter? player)
    {
        if (player == null || conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51])
            return "等待角色就緒";
        if (clientState.IsPvP)
            return "僅在 PvE 使用";
        if (GetActionChoices(player.ClassJob.RowId).IsEmpty)
            return "僅支援機工士、召喚師與黑魔法師";
        if (player.IsDead)
            return "角色已倒下";
        return null;
    }

    private unsafe void ProcessEffect(ActionManager* manager, ObservedAction effect)
    {
        if (pendingCast is { } pending && effect.ActionId == pending.ActionId &&
            effect.ReceivedAt >= pending.RequestedAt &&
            (pending.Sequence is { } sequence ? effect.SourceSequence == sequence :
                effect.SourceSequence != 0 && effect.SourceSequence != pending.PreviousSequence &&
                effect.TargetId == pending.TargetId))
        {
            pendingCast = null;
            if (pending.IsBossPull)
                bossPull.Confirmed();
            castsConfirmed++;
            history.Add(new CastEntry(DateTimeOffset.Now, effect.ActionId, pending.IsTest));
            if (history.Count > HistoryLimit)
                history.RemoveAt(0);

            castStatus = $"{CastOrigin(pending.IsTest)}已施放{SkillName(effect.ActionId)}";
            timer.GcdConfirmed(effect.ReceivedAt);
        }

        if (!timer.IsRunning || effect.SourceSequence == 0 || (effect.GlobalSequence != 0 && lastGcdSequence == effect.GlobalSequence))
            return;

        if (manager->GetRecastGroup((int)GameActionType.Action, effect.ActionId) == GlobalRecastGroup ||
            manager->GetAdditionalRecastGroup(GameActionType.Action, effect.ActionId) == GlobalRecastGroup)
        {
            lastGcdSequence = effect.GlobalSequence;
            timer.GcdConfirmed(effect.ReceivedAt);
        }
    }

    private enum SmnAction : uint
    {
        Ruin1 = 163,
        Ruin2 = 172,
        Ruin3 = 3579,
        FountainOfFire = 16514,
        RubyRuin1 = 25808,
        TopazRuin1 = 25809,
        EmeraldRuin1 = 25810,
        RubyRuin2 = 25811,
        TopazRuin2 = 25812,
        EmeraldRuin2 = 25813,
        RubyRuin3 = 25817,
        TopazRuin3 = 25818,
        EmeraldRuin3 = 25819,
        AstralImpulse = 25820,
        RubyRite = 25823,
        TopazRite = 25824,
        EmeraldRite = 25825,
        Gemshine = 25883,
        UmbralImpulse = 36994,
    }

    private enum BlmAction : uint
    {
        Fire1 = 141,
        Blizzard1 = 142,
        Fire3 = 152,
        Blizzard3 = 154,
        Scathe = 156,
        Xenoglossy = 16507,
        Paradox = 25797,
    }

    private static ReadOnlySpan<uint> GetActionChoices(uint job) => job switch
    {
        MachinistJobId => [SplitShotId],
        SummonerJobId => [(uint)SmnAction.Gemshine, (uint)SmnAction.Ruin1],
        BlackMageJobId => [(uint)BlmAction.Scathe, (uint)BlmAction.Blizzard1, (uint)BlmAction.Fire1,
            (uint)BlmAction.Blizzard3, (uint)BlmAction.Fire3, (uint)BlmAction.Xenoglossy],
        _ => []
    };

    // Single-target GCD attacks without movement, including level-sync and phase replacements.
    private static bool IsRecoveryAction(uint job, uint action) => job switch
    {
        MachinistJobId => action is SplitShotId or HeatedSplitShotId,
        SummonerJobId => (SmnAction)action is SmnAction.Ruin1 or SmnAction.Ruin2 or SmnAction.Ruin3
            or SmnAction.AstralImpulse or SmnAction.FountainOfFire or SmnAction.UmbralImpulse
            or SmnAction.RubyRuin1 or SmnAction.RubyRuin2 or SmnAction.RubyRuin3 or SmnAction.RubyRite
            or SmnAction.TopazRuin1 or SmnAction.TopazRuin2 or SmnAction.TopazRuin3 or SmnAction.TopazRite
            or SmnAction.EmeraldRuin1 or SmnAction.EmeraldRuin2 or SmnAction.EmeraldRuin3 or SmnAction.EmeraldRite,
        BlackMageJobId => (BlmAction)action is BlmAction.Scathe or BlmAction.Blizzard1 or BlmAction.Fire1
            or BlmAction.Blizzard3 or BlmAction.Fire3 or BlmAction.Xenoglossy or BlmAction.Paradox,
        _ => false
    };

    private static unsafe RecoveryAction? FindAvailableAction(IPlayerCharacter player, ActionManager* manager, IGameObject target)
    {
        uint job = player.ClassJob.RowId;
        var nativeTarget = (GameObject*)target.Address;
        RecoveryAction? best = null;
        foreach (uint choice in GetActionChoices(job))
        {
            uint actionId = manager->GetAdjustedActionId(choice);
            if (!IsRecoveryAction(job, actionId) ||
                !ActionManager.CanUseActionOnTarget(actionId, nativeTarget) ||
                ActionManager.GetActionInRangeOrLoS(actionId, (GameObject*)player.Address, nativeTarget) != 0 ||
                manager->GetActionStatus(GameActionType.Action, actionId, target.GameObjectId) != 0)
                continue;

            int castTime = ActionManager.GetAdjustedCastTime(GameActionType.Action, actionId, true);
            var action = new RecoveryAction(target, actionId, castTime);
            if (castTime == 0) return action;
            if (best == null || castTime < best.Value.CastTime) best = action;
        }
        return best;
    }

    private unsafe RecoveryAction? FindPullAction(IPlayerCharacter player, ActionManager* manager)
    {
        RecoveryAction? closest = null;
        float distanceSquared = float.PositiveInfinity;
        var playerPosition = player.Position;
        foreach (var obj in objects)
        {
            if (obj is not IBattleNpc { IsTargetable: true, IsDead: false, CurrentHp: > 0, Address: not 0 } npc ||
                (BattleNpcSubKind)npc.SubKind != BattleNpcSubKind.Combatant)
                continue;
            float distance = Vector3.DistanceSquared(playerPosition, npc.Position);
            if (distance >= distanceSquared || FindAvailableAction(player, manager, npc) is not { } action)
                continue;
            closest = action;
            distanceSquared = distance;
        }
        return closest;
    }

    private unsafe void TryCast(
        long now, bool isTest, IPlayerCharacter? player, ActionManager* manager, string? restriction,
        bool isBossPull = false)
    {
        var origin = CastOrigin(isTest);
        if (restriction != null || player == null || manager == null)
        {
            castStatus = $"{origin}{restriction ?? "技能系統尚未就緒"}";
            return;
        }

        if (manager->ActionQueued || manager->AnimationLock > 0 || player.IsCasting)
        {
            castStatus = $"{origin}當前正在執行其他技能";
            return;
        }

        var target = targets.Target;
        if (!isBossPull && target is not { IsTargetable: true, IsDead: false, Address: not 0 })
        {
            castStatus = $"{origin}請選擇可攻擊的存活目標";
            return;
        }
        var available = isBossPull ? FindPullAction(player, manager) : FindAvailableAction(player, manager, target!);
        if (available is not { } action)
        {
            castStatus = $"{origin}目前沒有可對目標施放的攻擊技能";
            return;
        }

        // This entry point executes immediately. The regular action queue remains available to the player.
        var position = action.Target.Position;
        var before = manager->LastUsedActionSequence;
        bool dispatched = manager->UseActionLocation(GameActionType.Action, action.Id, action.Target.GameObjectId, &position);
        ushort after = manager->LastUsedActionSequence;
        bool castStarted = action.CastTime > 0 && manager->CastActionId == action.Id &&
            manager->CastTimeTotal > manager->CastTimeElapsed;
        if ((!dispatched || after == before) && !castStarted)
        {
            castStatus = $"{origin}{SkillName(action.Id)}未發出";
            return;
        }

        if (isBossPull)
            targets.Target = action.Target;
        pendingCast = new PendingCast(action.Id, after != before ? after : null, before, action.Target.GameObjectId,
            now, now + action.CastTime + ConfirmationTimeoutMilliseconds, isTest, isBossPull);
        castStatus = $"{origin}已發出{SkillName(action.Id)}，等待生效確認";
    }

    private string SkillName(uint actionId) => actionId switch
    {
        SplitShotId => "分裂彈",
        HeatedSplitShotId => "熱分裂彈",
        _ => gameData.GetExcelSheet<ActionRow>().GetRowOrDefault(actionId)?.Name.ExtractText() ?? $"技能 #{actionId}"
    };
    private static string CastOrigin(bool isTest) => isTest ? "測試 · " : "自動 · ";

    private readonly record struct ObservedAction(
        uint PlayerId, uint ActionId, ushort SourceSequence, uint GlobalSequence, ulong TargetId, long ReceivedAt);
    private readonly record struct RecoveryAction(IGameObject Target, uint Id, int CastTime);
    private readonly record struct PendingCast(uint ActionId, ushort? Sequence, ushort PreviousSequence,
        ulong TargetId, long RequestedAt, long ConfirmBy, bool IsTest, bool IsBossPull);
    private readonly record struct CastEntry(DateTimeOffset Time, uint ActionId, bool IsTest);
}
