using System;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;
using DeepDungeon.Fsd.Dalamud.Actions;
using global::Dalamud.Game.ClientState.Conditions;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Helpers;

internal sealed class RecoveryPotionHelper(FsdSettings configuration)
{
    private readonly RecoveryPotionPolicy _policy = new();
    private long _nextDiagnostic;
    private long _retryAfterError;

    public void Update(in DeepDungeonStateSnapshot state)
    {
        if (!configuration.AutoUseRecoveryPotion) return;
        long now = Environment.TickCount64;
        try
        {
            int threshold = configuration.RecoveryPotionHpThresholdPercent;
            if (now < _retryAfterError || !_policy.ShouldCheck(now, threshold) || PreEcho.MechanicExecutionState.ActionsBlocked ||
                Service.Condition[ConditionFlag.BetweenAreas] || Service.Condition[ConditionFlag.BetweenAreas51] ||
                Service.LocalPlayer is not { IsDead: false } player) return;

            bool dark = false, recovering = false;
            foreach (var status in player.StatusList)
            {
                if (status.StatusId == FsdStatusIds.HealthRecovering && status.RemainingTime >= 3f)
                    recovering = true;
                if (status.StatusId == PreEcho.Pt99TargetPolicy.DarkStatusId) dark = true;
            }
            bool maintain = dark && state is { IsInDuty: true, DungeonId: 4, Floor: 99 } &&
                Service.Condition[ConditionFlag.InCombat];
            if (!_policy.Due(now, player.CurrentHp, player.MaxHp, threshold,
                maintain, recovering, player.IsCasting || Service.Condition[ConditionFlag.Casting])) return;
            if (!DeepDungeonHelper.TryGetRecoveryPotionForCurrentDungeon(out uint id, out _)) return;

            if (!FsdItemExecutor.IsItemReady(id))
            {
                _policy.CooldownObserved(now);
                if (now >= _nextDiagnostic)
                {
                    _nextDiagnostic = now + 5000;
                    Service.Log.Debug($"[RecoveryPotion] Waiting for item {id}, HP={player.CurrentHp}/{player.MaxHp}");
                }
                return;
            }
            bool accepted = FsdItemExecutor.UseItem(id);
            _policy.Attempted(now, accepted);
            if (accepted || now >= _nextDiagnostic)
            {
                _nextDiagnostic = now + 1000;
                Service.Log.Debug($"[RecoveryPotion] Item={id}, HP={player.CurrentHp}/{player.MaxHp}, accepted={accepted}");
            }
        }
        catch (Exception ex)
        {
            _retryAfterError = now + 200;
            if (now < _nextDiagnostic) return;
            _nextDiagnostic = now + 5000;
            Service.Log.Warning(ex, "[RecoveryPotion] Could not evaluate potion use, will retry.");
        }
    }
}
