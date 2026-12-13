using MasterPlayer.MechanicRuntime;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Floor;

internal sealed partial class FloorExplorationController
{
    private bool _hohOpenFloorSafetyDone;
    private int _hohOpenFloorSafetyRejectedDispatches;
    private DateTime? _hohOpenFloorSafetyWaitStartedAtUtc;

    internal unsafe bool PrepareHohOpenFloorSafety(InstanceContentDeepDungeon* dd)
    {
        if (dd == null || Kind != FloorRuntimeKind.Normal ||
            _phase is not (FloorPhase.FloorSetup or FloorPhase.FloorActive) ||
            Service.LocalPlayer is not { IsDead: false })
            return false;

        const uint safety = FloorInitPlanner.SafetyPomanderSlotIndex;
        bool applies = HohOpenFloorSafetyPolicy.AppliesToFloor(
            dd->DeepDungeonId, dd->Floor, dd->LayoutInitializationType, _ctx?.Duty.IsBossFloor == true);
        if (!applies || _hohOpenFloorSafetyDone)
            return false;

        bool activeOrConfirmed = _pomanderManager.IsActive(safety) ||
            _ctx?.Knowledge.Floor?.WasPomanderUseConfirmed(safety) == true;
        if (activeOrConfirmed)
        {
            _hohOpenFloorSafetyDone = true;
            return false;
        }

        bool pendingSafety = ItemUse.Pending?.Purpose == FloorItemUsePurpose.HohOpenFloorSafety;
        bool pomandersAllowed = DeepDungeonFloorItemUsePolicy.CanUsePomanders(dd->DeepDungeonBanId);
        bool safetyAvailable = IsPomanderAvailableForFloorUse(safety);

        var now = DateTime.UtcNow;
        if (pomandersAllowed && safetyAvailable && !pendingSafety)
            _hohOpenFloorSafetyWaitStartedAtUtc ??= now;

        int elapsedMs = _hohOpenFloorSafetyWaitStartedAtUtc is { } startedAt
            ? (int)Math.Clamp((now - startedAt).TotalMilliseconds, 0, int.MaxValue)
            : 0;

        var decision = HohOpenFloorSafetyPolicy.Decide(new HohOpenFloorSafetySnapshot(
            Applies: applies,
            CompletedOrAbandoned: _hohOpenFloorSafetyDone,
            SafetyActiveOrConfirmed: activeOrConfirmed,
            PomandersAllowed: pomandersAllowed,
            SafetyAvailable: safetyAvailable,
            PendingSafety: pendingSafety,
            CanAttemptUse: CanAttemptPomanderUse(),
            RejectedDispatches: _hohOpenFloorSafetyRejectedDispatches,
            ElapsedWaitMilliseconds: elapsedMs));

        switch (decision)
        {
            case HohOpenFloorSafetyAction.Wait:
                _status = pendingSafety
                    ? "天宮大平層：等待咒印解除確認"
                    : "天宮大平層：準備施放咒印解除";
                return true;
            case HohOpenFloorSafetyAction.DispatchSafety:
                if (TryUsePomander(safety, dd, "HoH 90-99 open-floor safety", FloorItemUsePurpose.HohOpenFloorSafety))
                {
                    _status = "天宮大平層：已施放咒印解除，等待確認";
                    return true;
                }
                _hohOpenFloorSafetyRejectedDispatches++;
                if (_hohOpenFloorSafetyRejectedDispatches >= HohOpenFloorSafetyPolicy.MaximumRejectedDispatches)
                {
                    AbandonHohOpenFloorSafety(dd->Floor, "dispatch-rejected");
                    return false;
                }
                return true;
            default:
                if (pomandersAllowed && safetyAvailable &&
                    (_hohOpenFloorSafetyRejectedDispatches >= HohOpenFloorSafetyPolicy.MaximumRejectedDispatches ||
                     elapsedMs >= HohOpenFloorSafetyPolicy.MaximumWaitMilliseconds))
                {
                    AbandonHohOpenFloorSafety(dd->Floor, "wait-timeout");
                }
                return false;
        }
    }

    internal void ObserveHohOpenFloorSafetyExhausted(PendingFloorItemUse pending)
    {
        if (pending.Purpose == FloorItemUsePurpose.HohOpenFloorSafety)
            AbandonHohOpenFloorSafety(Floor, "confirmation-exhausted");
    }

    private void AbandonHohOpenFloorSafety(byte floor, string reason)
    {
        if (_hohOpenFloorSafetyDone) return;
        _hohOpenFloorSafetyDone = true;
        Service.Log.Warning($"[FloorPhase] HoH open-floor Safety did not complete on floor {floor} ({reason}); continuing normal flow.");
        RecordReplayEvent("hoh-open-floor-safety-skipped", new { floor, reason });
    }

    internal unsafe bool PrepareHohPassage(InstanceContentDeepDungeon* dd)
    {
        const uint safety = FloorInitPlanner.SafetyPomanderSlotIndex, concealment = 12, concealedStatus = 1496;
        if (!FloorTerrainProfile.IsHohOpenFloor(dd->DeepDungeonId, dd->LayoutInitializationType) ||
            _siteDriver?.Head?.Kind is not (Coord.ObjectiveSiteKind.Passage or Coord.ObjectiveSiteKind.PassageSearch) ||
            !DeepDungeonFloorItemUsePolicy.CanUsePomanders(dd->DeepDungeonBanId))
            return false;

        if (_pomanderManager.IsActive(safety) || _ctx?.Knowledge.Floor?.WasPomanderUseConfirmed(safety) == true)
            return false;

        uint slot = IsPomanderAvailableForFloorUse(safety) ? safety : concealment;
        if (slot == concealment && (HasLocalPlayerStatus(concealedStatus) || !IsPomanderAvailableForFloorUse(slot)))
            return ItemUse.Pending?.Purpose == FloorItemUsePurpose.HohPassage;

        return !CanAttemptPomanderUse() || TryUsePomander(slot, dd,
            slot == safety ? "HoH passage safety" : "HoH passage concealment",
            FloorItemUsePurpose.HohPassage);
    }

    internal void ObserveFalsePassage()
    {
        if (IsDisposed || DungeonId != 2 || _ctx?.Duty.IsTransitioning != false ||
            _ctx.Duty.Floor != Floor) return;
        // Message 9217 is an observation edge, not a floor-local identity blacklist.
        // Eligibility always comes from the next native object-state observation.
        ObjectEvidence.Invalidate();
        if (ObjectEvidence.Current is not { Available: true } evidence ||
            Service.LocalPlayer is not { } player) return;
        ulong actorId = 0;
        var triggerRange = new NavigationRange(1.5f);
        foreach (var actor in evidence.PassageActors)
        {
            if (!triggerRange.Contains(player.Position, actor.Position)) continue;
            // The native message names no actor. Associate only an unambiguous
            // nearby trigger; do not reject an unrelated committed destination.
            if (actorId != 0) return;
            actorId = actor.GameObjectId;
        }
        RecordReplayEvent("false-passage-observed", new { floor = Floor, actorId, logMessageId = 9217, player.Position,
            sceneObservation = DeepDungeon.Fsd.Dalamud.GameState.DeepDungeonSceneObservation.CaptureCurrent() });
    }
}
