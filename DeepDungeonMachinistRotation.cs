using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using PreEcho;
using ActionRow = Lumina.Excel.Sheets.Action;
using BattleNpcSubKind = Dalamud.Game.ClientState.Objects.Enums.BattleNpcSubKind;
using GameActionType = FFXIVClientStructs.FFXIV.Client.Game.ActionType;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace NewFolderThree;

internal sealed unsafe class DeepDungeonMachinistRotation : IDisposable
{
    private const int GlobalRecastGroup = 57;
    private const long DispatchCooldownMs = 150;
    private const long HyperchargeHoldMs = 350;
    private const long ReassembleHoldMs = 1200;
    private const long WildfireHoldMs = 1800;
    private const long BioblasterHoldMs = 10000;
    private const long MitigationHoldMs = 12000;
    private const long RsrDisableRetryMs = 5000;

    private readonly Configuration _configuration;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;
    private readonly IObjectTable _objects;
    private readonly ITargetManager _targets;
    private readonly IJobGauges _jobGauges;
    private readonly IDataManager _data;
    private readonly ICommandManager _commands;
    private readonly IPluginLog _log;
    private readonly List<SmartAoeEnemy> _enemyBuffer = new(32);

    private long _lastDispatchTick;
    private long _lastHyperchargeTick;
    private long _lastReassembleTick;
    private long _lastWildfireTick;
    private long _lastBioblasterTick;
    private long _lastMitigationTick;
    private long _nextRsrDisableAttemptTick;
    private bool _rsrDisabledForSession;
    private bool _disposed;

    // Diagnostics for live UI & MCP inspection
    public string Status { get; private set; } = "待機中";
    public string LastActionSummary { get; private set; } = "尚未施放";
    public uint LastDispatchedActionId { get; private set; }
    public long TotalDispatches { get; private set; }
    public long OgcdDispatches { get; private set; }
    public long GcdDispatches { get; private set; }
    public long AbilityBanSkips { get; private set; }
    public long SmartAoeBlocks { get; private set; }
    public bool LastAbilitiesProhibited { get; private set; }
    public bool LastWeaponskillsProhibited { get; private set; }
    public bool LastYAxisOffsetActive { get; private set; }
    public SmartAoeMode LastEffectiveAoeMode { get; private set; } = SmartAoeMode.AlwaysAllow;
    public SmartAoeEvaluation LastSmartAoe { get; private set; }
    public byte LastHeat { get; private set; }
    public byte LastBattery { get; private set; }
    public bool LastIsOverheated { get; private set; }
    public bool IsActiveForMachinist { get; private set; }

    public DeepDungeonMachinistRotation(
        Configuration configuration,
        IClientState clientState,
        ICondition condition,
        IObjectTable objects,
        ITargetManager targets,
        IJobGauges jobGauges,
        IDataManager data,
        ICommandManager commands,
        IPluginLog log)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _clientState = clientState ?? throw new ArgumentNullException(nameof(clientState));
        _condition = condition ?? throw new ArgumentNullException(nameof(condition));
        _objects = objects ?? throw new ArgumentNullException(nameof(objects));
        _targets = targets ?? throw new ArgumentNullException(nameof(targets));
        _jobGauges = jobGauges ?? throw new ArgumentNullException(nameof(jobGauges));
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public bool ShouldSuppressExternalRsr(bool fsdActive, bool connected)
    {
        if (!_configuration.BuiltInMachinistRotationEnabled || !connected || _clientState.IsPvP)
            return false;
        var player = _objects.LocalPlayer;
        if (player == null || player.ClassJob.RowId != PotdMachinistActionPolicy.MachinistJobId)
            return false;
        return fsdActive || (_configuration.MachinistActiveOutsideFsdInDeepDungeon && _condition[ConditionFlag.InDeepDungeon]);
    }

    public void Update(
        bool fsdActive,
        bool canAttack,
        bool canBossAttack,
        bool connected,
        in DeepDungeonStateSnapshot duty,
        bool yAxisOffsetActive = false)
    {
        IsActiveForMachinist = false;
        if (_disposed || !_configuration.BuiltInMachinistRotationEnabled)
        {
            Status = "已關閉";
            _rsrDisabledForSession = false;
            return;
        }

        if (!connected || !_clientState.IsLoggedIn)
        {
            Status = "未登入";
            _rsrDisabledForSession = false;
            return;
        }

        if (_clientState.IsPvP)
        {
            Status = "僅支援 PvE";
            return;
        }

        var player = _objects.LocalPlayer;
        if (player == null || player.ClassJob.RowId != PotdMachinistActionPolicy.MachinistJobId)
        {
            Status = "目前職業非機工士";
            _rsrDisabledForSession = false;
            return;
        }

        bool inDeepDungeon = duty.IsInDuty || _condition[ConditionFlag.InDeepDungeon];
        bool allowedByScope = fsdActive || (_configuration.MachinistActiveOutsideFsdInDeepDungeon && inDeepDungeon);
        if (!allowedByScope)
        {
            Status = "等待 FSD 運行";
            _rsrDisabledForSession = false;
            return;
        }

        IsActiveForMachinist = true;
        long now = Environment.TickCount64;
        EnsureRsrDisabledIfConfigured(now);

        if (_condition[ConditionFlag.BetweenAreas] ||
            _condition[ConditionFlag.BetweenAreas51] ||
            _condition[ConditionFlag.OccupiedInEvent] ||
            _condition[ConditionFlag.OccupiedInQuestEvent] ||
            _condition[ConditionFlag.WatchingCutscene] ||
            _condition[ConditionFlag.Mounted] ||
            player.IsDead)
        {
            Status = player.IsDead ? "角色已倒下" : "等待轉場/過場結束";
            return;
        }

        if (fsdActive && !canAttack)
        {
            Status = "等待 FSD 允許輸出";
            return;
        }

        bool inCombat = _condition[ConditionFlag.InCombat];
        bool isBossFloor = duty.IsValid && duty.FloorKind == DeepDungeonFloorKind.Boss;
        if (fsdActive && isBossFloor && !inCombat && !canBossAttack)
        {
            Status = "等待首領戰就位";
            return;
        }

        if (MechanicExecutionState.ActionsBlocked)
        {
            Status = "機制鎖定行動";
            return;
        }

        if (player.IsCasting)
        {
            Status = "詠唱中";
            return;
        }

        var manager = ActionManager.Instance();
        if (manager == null)
        {
            Status = "ActionManager 不可用";
            return;
        }

        var target = _targets.Target as IBattleChara;
        if (target == null ||
            target.ObjectKind != ObjectKind.BattleNpc ||
            (BattleNpcSubKind)target.SubKind != BattleNpcSubKind.Combatant ||
            !target.IsTargetable ||
            target.IsDead ||
            target.CurrentHp == 0 ||
            target.Address == 0)
        {
            Status = "等待目標";
            return;
        }

        if (now - _lastDispatchTick < DispatchCooldownMs)
            return;

        // Read player statuses
        bool abilitiesProhibited = false;
        bool weaponskillsProhibited = false;
        bool playerIncapacitated = false;
        bool hasReassembled = false;
        bool hasWildfireSelf = false;
        bool hasRangedMit = false;
        bool isDeepDungeonHaste = false;
        float hyperchargedRemaining = 0f;
        float excavatorRemaining = 0f;
        float fullMetalRemaining = 0f;

        foreach (var st in player.StatusList)
        {
            uint sid = st.StatusId;
            if (sid == 0) continue;
            if (MchStatusIds.IsAbilityProhibited(sid)) abilitiesProhibited = true;
            if (MchStatusIds.IsWeaponskillProhibited(sid)) weaponskillsProhibited = true;
            if (MchStatusIds.IsPlayerIncapacitated(sid)) playerIncapacitated = true;
            if (MchStatusIds.IsPyreticOrAccelBomb(sid) && st.RemainingTime is > 0f and <= 1.6f)
                playerIncapacitated = true;
            if (MchStatusIds.IsRangedMitigation(sid)) hasRangedMit = true;
            if (sid == MchStatusIds.DeepDungeonHaste) isDeepDungeonHaste = true;
            if (sid == MchStatusIds.Reassembled) hasReassembled = true;
            if (sid == MchStatusIds.WildfireSelf) hasWildfireSelf = true;
            if (sid == MchStatusIds.Hypercharged) hyperchargedRemaining = Math.Max(hyperchargedRemaining, st.RemainingTime);
            if (sid == MchStatusIds.ExcavatorReady) excavatorRemaining = Math.Max(excavatorRemaining, st.RemainingTime);
            if (sid == MchStatusIds.FullMetalMachinist) fullMetalRemaining = Math.Max(fullMetalRemaining, st.RemainingTime);
        }

        LastAbilitiesProhibited = abilitiesProhibited;
        LastWeaponskillsProhibited = weaponskillsProhibited;

        // Read target statuses
        bool targetInvulnerable = false;
        bool targetHasDismantle = false;
        bool targetHasWildfire = false;
        foreach (var st in target.StatusList)
        {
            uint sid = st.StatusId;
            if (sid == 0) continue;
            if (MchStatusIds.IsTargetInvulnerableForMachinist(sid)) targetInvulnerable = true;
            if (sid == MchStatusIds.Dismantled) targetHasDismantle = true;
            if (sid == MchStatusIds.WildfireTarget) targetHasWildfire = true;
        }

        // Read MCH gauge
        var gauge = _jobGauges.Get<MCHGauge>();
        byte heat = gauge.Heat;
        byte battery = gauge.Battery;
        bool isOverheated = gauge.IsOverheated;
        float overheatRemaining = Math.Max(0f, gauge.OverheatTimeRemaining / 1000f);
        bool isRobotActive = gauge.IsRobotActive;
        LastHeat = heat;
        LastBattery = battery;
        LastIsOverheated = isOverheated;

        // Read GCD & animation lock
        float animLock = manager->AnimationLock;
        bool actionQueued = manager->ActionQueued;
        RecastDetail* gcdDetail = manager->GetRecastGroupDetail(GlobalRecastGroup);
        float gcdTotal = gcdDetail != null && gcdDetail->Total > 0.5f
            ? gcdDetail->Total
            : Math.Max(1.5f, ActionManager.GetAdjustedRecastTime(GameActionType.Action, MchActionIds.SplitShot, true) / 1000f);
        float gcdRemaining = gcdDetail != null && gcdDetail->IsActive
            ? Math.Max(0f, gcdDetail->Total - gcdDetail->Elapsed)
            : 0f;

        float minWeaveGcd = (isOverheated || isDeepDungeonHaste)
            ? DeepDungeonMachinistPolicy.FastOgcdWeaveMinGcdRemaining
            : DeepDungeonMachinistPolicy.OgcdWeaveMinGcdRemaining;
        bool canUseGcd = !actionQueued && gcdRemaining <= DeepDungeonMachinistPolicy.GcdQueueWindowSeconds && animLock <= 0.15f;
        bool canWeaveOgcd = !actionQueued && animLock <= 0.05f && gcdRemaining >= minWeaveGcd;
        bool targetInterruptible = target.IsCasting && target.IsCastInterruptible;
        bool emergencyHealNeeded = player.MaxHp > 0 &&
            (float)player.CurrentHp / player.MaxHp <= DeepDungeonMachinistPolicy.EmergencyHealHpRatio;
        bool canEmergencyOgcd = !actionQueued && animLock <= 0.05f && inCombat && !abilitiesProhibited &&
            (targetInterruptible || emergencyHealNeeded);

        if (!canUseGcd && !canWeaveOgcd && !canEmergencyOgcd)
        {
            Status = abilitiesProhibited ? "能力封印（等待戰技CD）" : "等待技能窗口";
            return;
        }

        // Evaluate Smart AoE against live hostile BattleNpcs (scoped to restricted floors when configured)
        uint dungeonId = duty.IsValid ? duty.DungeonId : 0;
        int floor = duty.IsValid ? duty.Floor : 0;
        SmartAoeMode effectiveAoeMode = DeepDungeonSmartAoePolicy.ResolveEffectiveMode(
            _configuration.MachinistSmartAoeMode, dungeonId, floor);
        LastEffectiveAoeMode = effectiveAoeMode;
        LastYAxisOffsetActive = yAxisOffsetActive;
        SmartAoeEvaluation smartAoe = EvaluateSmartAoe(player, target, effectiveAoeMode, yAxisOffsetActive);
        LastSmartAoe = smartAoe;
        if (!smartAoe.CircleAllowed && effectiveAoeMode == SmartAoeMode.SmartAlways)
            SmartAoeBlocks++;

        // Build skill readiness states
        byte level = player.Level;
        ulong playerId = player.GameObjectId;
        ulong targetId = target.GameObjectId;
        var nativePlayer = (GameObject*)player.Address;
        var nativeTarget = (GameObject*)target.Address;

        // Verify base offensive range/LoS using SplitShot (25m ranged check)
        uint splitAdjusted = manager->GetAdjustedActionId(MchActionIds.SplitShot);
        uint rangeCheck = ActionManager.GetActionInRangeOrLoS(splitAdjusted, nativePlayer, nativeTarget);
        if (rangeCheck is not (0 or 565))
        {
            Status = "目標超出射程或無視線";
            return;
        }

        bool isBossTarget = isBossFloor || target.MaxHp >= player.MaxHp * 8;
        bool isPreBossFloor = duty.IsValid && duty.Floor > 0 && duty.Floor % 10 == 9;
        bool passageOpen = false;
        if (isPreBossFloor)
        {
            var efw = EventFramework.Instance();
            var dd = efw != null ? efw->GetInstanceContentDeepDungeon() : null;
            passageOpen = dd != null && dd->PassageProgress >= 11;
        }

        var input = new MachinistRotationInput(
            PlayerLevel: level,
            InCombat: inCombat,
            IsBossTarget: isBossTarget,
            IsPreBossFloor: isPreBossFloor,
            PassageOpen: passageOpen,
            IsDeepDungeonHaste: isDeepDungeonHaste,
            PlayerCurrentHp: player.CurrentHp,
            PlayerMaxHp: player.MaxHp,
            TargetCurrentHp: target.CurrentHp,
            TargetMaxHp: target.MaxHp,
            TargetCastInterruptible: targetInterruptible,
            TargetHasDismantle: targetHasDismantle,
            PlayerHasRangedMitigation: hasRangedMit,
            AbilitiesProhibited: abilitiesProhibited,
            WeaponskillsProhibited: weaponskillsProhibited,
            PlayerIncapacitated: playerIncapacitated,
            TargetInvulnerable: targetInvulnerable,
            ActionsBlocked: false,
            CanWeaveOgcd: canWeaveOgcd,
            CanUseGcd: canUseGcd,
            GcdRemaining: gcdRemaining,
            GcdTotal: gcdTotal,
            ComboAction: manager->Combo.Action,
            ComboRemaining: manager->Combo.Timer,
            Heat: heat,
            Battery: battery,
            IsOverheated: isOverheated,
            OverheatRemaining: overheatRemaining,
            IsRobotActive: isRobotActive,
            HasReassembled: hasReassembled,
            HyperchargedRemaining: hyperchargedRemaining,
            ExcavatorReadyRemaining: excavatorRemaining,
            FullMetalMachinistRemaining: fullMetalRemaining,
            HasWildfireActive: hasWildfireSelf || targetHasWildfire,
            RecentlyUsedHypercharge: now - _lastHyperchargeTick < HyperchargeHoldMs,
            RecentlyUsedReassemble: now - _lastReassembleTick < ReassembleHoldMs,
            RecentlyUsedWildfire: now - _lastWildfireTick < WildfireHoldMs,
            RecentlyUsedBioblaster: now - _lastBioblasterTick < BioblasterHoldMs,
            RecentlyUsedMitigation: now - _lastMitigationTick < MitigationHoldMs,
            SmartAoe: smartAoe,
            HotShotOrAirAnchor: ProbeSkill(manager, level, level >= 76 ? MchActionIds.AirAnchor : MchActionIds.HotShot, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Drill: ProbeSkill(manager, level, MchActionIds.Drill, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Bioblaster: ProbeSkill(manager, level, MchActionIds.Bioblaster, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            ChainSaw: ProbeSkill(manager, level, MchActionIds.ChainSaw, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Excavator: ProbeSkill(manager, level, MchActionIds.Excavator, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            FullMetalField: ProbeSkill(manager, level, MchActionIds.FullMetalField, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            SpreadShotOrScattergun: ProbeSkill(manager, level, MchActionIds.SpreadShot, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            HeatBlastOrBlazingShot: ProbeSkill(manager, level, MchActionIds.HeatBlast, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            AutoCrossbow: ProbeSkill(manager, level, MchActionIds.AutoCrossbow, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Reassemble: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.Reassemble, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            GaussOrDoubleCheck: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.GaussRound, nativePlayer, nativeTarget, targetId, isOgcd: true, targetsSelf: false, gcdRemaining),
            RicochetOrCheckmate: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.Ricochet, nativePlayer, nativeTarget, targetId, isOgcd: true, targetsSelf: false, gcdRemaining),
            Hypercharge: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.Hypercharge, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Wildfire: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.Wildfire, nativePlayer, nativeTarget, targetId, isOgcd: true, targetsSelf: false, gcdRemaining),
            QueenOrRook: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.RookAutoturret, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            BarrelStabilizer: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.BarrelStabilizer, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            HeadGraze: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.HeadGraze, nativePlayer, nativeTarget, targetId, isOgcd: true, targetsSelf: false, gcdRemaining),
            SecondWind: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.SecondWind, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Tactician: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.Tactician, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Dismantle: abilitiesProhibited ? default : ProbeSkill(manager, level, MchActionIds.Dismantle, nativePlayer, nativeTarget, targetId, isOgcd: true, targetsSelf: false, gcdRemaining),
            CanEmergencyOgcd: canEmergencyOgcd);

        if (abilitiesProhibited && inCombat && canWeaveOgcd)
            AbilityBanSkips++;

        var decision = DeepDungeonMachinistPolicy.Decide(input);
        if (decision.ActionId == 0)
        {
            Status = decision.Reason;
            return;
        }

        uint adjustedId = manager->GetAdjustedActionId(decision.ActionId);
        ulong useTargetId = decision.TargetsSelf ? playerId : targetId;
        if (!decision.TargetsSelf)
        {
            if (!ActionManager.CanUseActionOnTarget(adjustedId, nativeTarget) ||
                ActionManager.GetActionInRangeOrLoS(adjustedId, nativePlayer, nativeTarget) is not (0 or 565))
            {
                Status = $"目標不符合 {SkillName(adjustedId)} 施放條件";
                return;
            }
        }

        bool dispatched = manager->UseAction(
            GameActionType.Action,
            adjustedId,
            useTargetId,
            0,
            ActionManager.UseActionMode.None,
            0,
            null);

        if (!dispatched)
        {
            Status = $"{SkillName(adjustedId)} 未被接受";
            return;
        }

        _lastDispatchTick = now;
        LastDispatchedActionId = adjustedId;
        TotalDispatches++;
        if (decision.IsOgcd) OgcdDispatches++;
        else GcdDispatches++;

        if (decision.ActionId == MchActionIds.Hypercharge) _lastHyperchargeTick = now;
        else if (decision.ActionId == MchActionIds.Reassemble) _lastReassembleTick = now;
        else if (decision.ActionId == MchActionIds.Wildfire) _lastWildfireTick = now;
        else if (decision.ActionId == MchActionIds.Bioblaster) _lastBioblasterTick = now;
        else if (decision.ActionId is MchActionIds.Tactician or MchActionIds.Dismantle) _lastMitigationTick = now;

        string name = SkillName(adjustedId);
        LastActionSummary = $"{name} ({decision.Reason})";
        Status = abilitiesProhibited
            ? $"能力封印中 · {name}"
            : $"運行中 · {name}";
    }

    private SmartAoeEvaluation EvaluateSmartAoe(IPlayerCharacter player, IBattleChara primaryTarget, SmartAoeMode effectiveMode, bool yAxisOffsetActive)
    {
        _enemyBuffer.Clear();
        ulong primaryId = primaryTarget.GameObjectId;

        foreach (var obj in _objects)
        {
            if (obj is not IBattleNpc { IsTargetable: true, IsDead: false, CurrentHp: > 0, Address: not 0 } npc ||
                (BattleNpcSubKind)npc.SubKind != BattleNpcSubKind.Combatant)
            {
                continue;
            }

            bool isPrimary = npc.GameObjectId == primaryId;
            var native = (Character*)npc.Address;
            bool enemyInCombat = native != null && native->InCombat;
            _enemyBuffer.Add(new SmartAoeEnemy(
                npc.GameObjectId,
                npc.Position,
                npc.HitboxRadius,
                enemyInCombat,
                isPrimary));
        }

        return DeepDungeonSmartAoePolicy.Evaluate(
            effectiveMode,
            player.Position,
            primaryTarget.Position,
            primaryTarget.HitboxRadius,
            _configuration.MachinistSmartAoeBuffer,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_enemyBuffer),
            yAxisOffsetActive: yAxisOffsetActive);
    }

    private MachinistSkillState ProbeSkill(
        ActionManager* manager,
        byte playerLevel,
        uint baseActionId,
        GameObject* nativePlayer,
        GameObject* nativeTarget,
        ulong targetId,
        bool isOgcd,
        bool targetsSelf,
        float gcdRemaining)
    {
        uint adjustedId = manager->GetAdjustedActionId(baseActionId);
        if (adjustedId == 0)
            return default;
        // Never allow Wildfire (2878) when it has morphed into Detonator (16766) while Wildfire is active!
        if (baseActionId == MchActionIds.Wildfire && adjustedId != MchActionIds.Wildfire)
            return default;

        var row = _data.GetExcelSheet<ActionRow>()?.GetRowOrDefault(adjustedId);
        if (row == null || row.Value.ClassJobLevel > playerLevel)
            return default;

        // Check basic learn/status/proc/gauge prerequisites via GetActionStatus(checkRecastActive: false).
        // For skills requiring procs (Excavator/FullMetalField) or Heat/Battery (Hypercharge/Queen/HeatBlast),
        // GetActionStatus(..., checkRecastActive: false) accurately enforces unlock, quest, proc, and gauge!
        uint statusIgnoreRecast = manager->GetActionStatus(
            GameActionType.Action, adjustedId, targetId, checkRecastActive: false, checkCastingActive: true);

        // Compute exact level-synced charge and recast timing (handles Lv58-93 Drill / synced charges properly).
        ushort maxCharges = Math.Max(ActionManager.GetMaxCharges(adjustedId, playerLevel), (ushort)1);
        ushort fullCharges = Math.Max(ActionManager.GetMaxCharges(adjustedId, 100u), (ushort)1);
        int singleMs = ActionManager.GetAdjustedRecastTime(GameActionType.Action, adjustedId, true);
        float singleCharge = singleMs > 0 ? singleMs / 1000f : 0f;

        int recastGroup = manager->GetRecastGroup((int)GameActionType.Action, adjustedId);
        RecastDetail* detail = recastGroup >= 0 && recastGroup != GlobalRecastGroup
            ? manager->GetRecastGroupDetail(recastGroup)
            : null;

        float charges;
        float cooldownToNext;
        float cooldownToFull;

        if (detail == null || !detail->IsActive || singleCharge <= 0.01f)
        {
            charges = maxCharges;
            cooldownToNext = 0f;
            cooldownToFull = 0f;
        }
        else
        {
            ushort curIntCharges;
            if (fullCharges > 1 && maxCharges == 1)
            {
                curIntCharges = detail->Elapsed >= singleCharge ? (ushort)1 : (ushort)0;
            }
            else
            {
                curIntCharges = (ushort)Math.Clamp((int)manager->GetCurrentCharges(adjustedId), 0, maxCharges);
            }

            if (curIntCharges >= maxCharges)
            {
                charges = maxCharges;
                cooldownToNext = 0f;
                cooldownToFull = 0f;
            }
            else
            {
                float elapsedInCurrent = detail->Elapsed % singleCharge;
                cooldownToNext = Math.Max(0f, singleCharge - elapsedInCurrent);
                charges = Math.Min(maxCharges, curIntCharges + elapsedInCurrent / singleCharge);
                cooldownToFull = Math.Max(0f, (maxCharges - curIntCharges - 1) * singleCharge + cooldownToNext);
            }
        }

        float cooldownRemaining = charges >= 1f ? 0f : cooldownToNext;

        bool readyNow;
        if (isOgcd)
        {
            // oGCD must be strictly ready now (status == 0 with recast check) and have >= 1 charge.
            readyNow = statusIgnoreRecast == 0 &&
                charges >= 1f &&
                manager->GetActionStatus(GameActionType.Action, adjustedId, targetId, checkRecastActive: true, checkCastingActive: true) == 0;
        }
        else
        {
            // GCD can be queued inside the 0.45s native queue window as long as its own recast is ready by GCD end.
            bool ownRecastReady = charges >= 1f || cooldownToNext <= Math.Max(gcdRemaining, DeepDungeonMachinistPolicy.GcdQueueWindowSeconds);
            readyNow = statusIgnoreRecast == 0 && ownRecastReady;
        }

        if (readyNow && !targetsSelf)
        {
            if (!ActionManager.CanUseActionOnTarget(adjustedId, nativeTarget) ||
                ActionManager.GetActionInRangeOrLoS(adjustedId, nativePlayer, nativeTarget) is not (0 or 565))
            {
                readyNow = false;
            }
        }

        return new MachinistSkillState(
            Unlocked: true,
            ReadyForUse: readyNow,
            CooldownRemaining: cooldownRemaining,
            CooldownToFull: cooldownToFull,
            Charges: charges,
            MaxCharges: maxCharges);
    }

    private void EnsureRsrDisabledIfConfigured(long now)
    {
        if (!_configuration.MachinistAutoDisableRsr || _rsrDisabledForSession || now < _nextRsrDisableAttemptTick)
            return;

        bool anyFailed = false;
        try
        {
            if (_commands.Commands.ContainsKey("/rsr"))
            {
                if (_commands.ProcessCommand("/rsr off"))
                    _log.Info("[BuiltInMCH] 已自動送出 /rsr off 以避免與內建機工循環衝突。");
                else
                    anyFailed = true;
            }
            if (_commands.Commands.ContainsKey("/aestop"))
            {
                if (_commands.ProcessCommand("/aestop"))
                    _log.Info("[BuiltInMCH] 已自動送出 /aestop 以避免與內建機工循環衝突。");
                else
                    anyFailed = true;
            }
        }
        catch (Exception ex)
        {
            anyFailed = true;
            _log.Warning(ex, "[BuiltInMCH] 關閉外部輸出插件失敗。");
        }

        if (anyFailed)
            _nextRsrDisableAttemptTick = now + RsrDisableRetryMs;
        else
            _rsrDisabledForSession = true;
    }

    private string SkillName(uint actionId) =>
        _data.GetExcelSheet<ActionRow>()?.GetRowOrDefault(actionId)?.Name.ToString() is { Length: > 0 } name
            ? name
            : $"技能 #{actionId}";

    private static readonly string[] SmartAoeModeLabels =
    [
        "按深宮推薦預設（死宮 141–199／天宮 91–99 啟用智能 AOE，其餘無限制 AOE）",
        "全程智能 AOE（所有樓層均檢測未進戰怪）",
        "純單體（強制禁用全部 AOE 技能）",
        "無限制 AOE（全程不檢測未進戰怪）"
    ];

    public void Draw()
    {
        ImGui.TextColored(new Vector4(0.45f, 0.85f, 0.6f, 1f), "適用深宮：死者宮殿、天之御柱");
        ImGui.Spacing();

        bool enabled = _configuration.BuiltInMachinistRotationEnabled;
        bool changed = ImGui.Checkbox("啟用內建深宮機工循環##mchEnabled", ref enabled);

        int mode = (int)_configuration.MachinistSmartAoeMode;
        if (mode < 0 || mode >= SmartAoeModeLabels.Length) mode = 0;
        ImGui.SetNextItemWidth(MathF.Max(360f, ImGui.GetContentRegionAvail().X - 96f));
        if (ImGui.Combo("AOE 策略##mchAoe", ref mode, SmartAoeModeLabels, SmartAoeModeLabels.Length))
        {
            _configuration.MachinistSmartAoeMode = (SmartAoeMode)mode;
            changed = true;
        }

        float buffer = _configuration.MachinistSmartAoeBuffer;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.SliderFloat("智能 AOE 安全緩衝距離 (m)##mchBuf", ref buffer, 0.5f, 5.0f, "%.1f m"))
        {
            _configuration.MachinistSmartAoeBuffer = float.IsFinite(buffer) ? Math.Clamp(buffer, 0.5f, 5.0f) : 2.0f;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("檢測目標周圍未進戰怪物時額外預留的安全半徑（默認 2.0m），防止巡邏怪走入 5m 圓形 / 25m 直線 / 12m 扇形範圍誤引。");

        bool autoDisableRsr = _configuration.MachinistAutoDisableRsr;
        if (ImGui.Checkbox("啟動時自動停用外部輸出插件（/rsr off、/aestop）##mchExt", ref autoDisableRsr))
        {
            _configuration.MachinistAutoDisableRsr = autoDisableRsr;
            _rsrDisabledForSession = false;
            changed = true;
        }

        bool outsideFsd = _configuration.MachinistActiveOutsideFsdInDeepDungeon;
        if (ImGui.Checkbox("深宮手動遊玩時也啟用（不限 FSD 運行中）##mchManual", ref outsideFsd))
        {
            _configuration.MachinistActiveOutsideFsdInDeepDungeon = outsideFsd;
            changed = true;
        }

        if (changed)
        {
            _configuration.BuiltInMachinistRotationEnabled = enabled;
            _configuration.SavePluginConfig();
        }
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
