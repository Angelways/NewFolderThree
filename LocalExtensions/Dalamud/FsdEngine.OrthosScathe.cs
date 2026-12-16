using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.Actions;
using DeepDungeon.Fsd.Dalamud.Runtime;
using global::Dalamud.Game.ClientState.Conditions;
using global::Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using static DeepDungeon.Fsd.Core.OrthosScathePolicy;

namespace DeepDungeon.Fsd.Dalamud;

public sealed partial class FsdApplication
{
    public bool UpdateRetreatScathe(bool available) => _module.UpdateRetreatScathe(available && IsRunActive);
}

internal partial class FsdEngine
{
    private readonly OrthosScathePolicy _scathe = new();
    private bool _reserved;
    private long _nextScatheError;

    internal bool UpdateRetreatScathe(bool available)
    {
        try
        {
            var context = _ddHost?.Context;
            bool reserve = available && CanStartBossCombat && context != null
                ? TryRetreatScathe(context) : _scathe.Reset();
            if (_reserved != reserve)
            {
                _reserved = reserve;
                context?.RecordDiagnostic?.Invoke("orthos-scathe-control", new {
                    floor = context.Duty.Floor, active = reserve, target = context.CombatAssist.SelectedId
                });
            }
            return reserve;
        }
        catch (Exception ex)
        {
            _reserved = false;
            if (Environment.TickCount64 >= _nextScatheError)
            {
                _nextScatheError = Environment.TickCount64 + 5000;
                Service.Log.Error($"[OrthosScathe] {ex}");
            }
            return _scathe.Reset();
        }
    }

    private unsafe bool TryRetreatScathe(RunContext context)
    {
        var (frame, target, retreating) = context.CombatAssist.ScatheRequest;
        if (target == 0 || frame != Service.Framework.LastUpdateUTC ||
            context.Duty is not { IsInDuty: true, IsTransitioning: false, IsTransporting: false, IsBossFloor: false } ||
            PreEcho.MechanicExecutionState.ActionsBlocked || !Service.Condition[ConditionFlag.InCombat] ||
            Service.Condition[ConditionFlag.BetweenAreas] || Service.Condition[ConditionFlag.BetweenAreas51] ||
            Service.LocalPlayer is not { IsDead: false, Address: not 0 } player ||
            Service.TargetManager.Target is not IBattleNpc { IsDead: false, IsTargetable: true, CurrentHp: > 0, Address: not 0 } enemy ||
            enemy.GameObjectId != target) return _scathe.Reset();

        long now = Environment.TickCount64;
        if (!_scathe.Update(now, context.Duty.DungeonId, context.Duty.Floor, player.ClassJob.RowId, target, retreating))
            return false;

        var manager = ActionManager.Instance();
        // Reserve across the recast, but yield if Scathe is unavailable (e.g. MP or line of sight).
        if (manager == null || manager->GetAdjustedActionId(Scathe) != Scathe ||
            !ActionManager.CanUseActionOnTarget(Scathe, (NativeObject*)enemy.Address) ||
            ActionManager.GetActionInRangeOrLoS(Scathe, (NativeObject*)player.Address, (NativeObject*)enemy.Address) != 0 ||
            manager->GetActionStatus(ActionType.Action, Scathe, target, false, false) != Service.ActionStatus_Ready)
            return _scathe.Reset();

        bool busy = player.IsCasting || manager->ActionQueued || manager->AnimationLock > 0 ||
            manager->CastActionId != 0 && manager->CastTimeElapsed < manager->CastTimeTotal;
        bool ready = !busy && manager->GetActionStatus(ActionType.Action, Scathe, target) == Service.ActionStatus_Ready;
        if (!_scathe.CanAttempt(now, busy, ready)) return true;

        bool accepted = FsdActionExecutor.TryUseAction(ActionType.Action, Scathe, target, requireReady: false);
        bool reserve = _scathe.Attempted(now, accepted);
        context.RecordDiagnostic?.Invoke("orthos-scathe-request", new {
            floor = context.Duty.Floor, target, action = Scathe, retreating, accepted, mp = player.CurrentMp
        });
        return reserve;
    }
}
