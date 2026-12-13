using System;
using DeepDungeon.Fsd.Core;
using System.Numerics;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud.Coord;

internal sealed class OpenChestOp(uint entityId, FloorChestLedger ledger, Vector3 position)
    : FloorOperation(FloorObjectiveKind.OpenPlannedChest, 10, 6)
{
    internal uint EntityId => entityId;
    private ChestTargetVerb? _arrived;
    private bool _attempted;
    private float _elapsed;
    private Vector3? _side;
    private bool _sideReached;

    internal override string Describe() => !_attempted ? base.Describe()
        : $"OpenChestOp({entityId}, {_elapsed:F1}s, {(_sideReached ? "retry" : _side.HasValue ? "side" : _elapsed >= 2 ? "closer" : "initial")})";
    internal override void OnPreempted() => _arrived = null;
    internal override Vector3? ChestPosition => position;
    internal override void OnNavArrived() => _arrived = Claim.Verb as ChestTargetVerb?;
    internal override bool ProtectsCommit => ledger.LastDispatch is { } last && last.EntityId == entityId &&
        DateTime.UtcNow - last.DispatchedAtUtc <= FloorChestLedger.ReplyWindow;

    internal override OpStatus Tick(in FloorFacts facts, INativeBoundary native, DateTime now, in OpAuthority authority)
    {
        var arrived = _arrived;
        _arrived = null;
        Claim = MoveClaim.Hold(Priority);
        if (!ledger.Entries.TryGetValue(entityId, out var entry) || entry.Resolved) return OpStatus.Succeeded;
        if (entry.InteractionTimedOut) return OpStatus.PolicySkipped;
        if (Failure.HasValue) return OpStatus.Failed;
        if (entry.Kind == FloorChestKind.Silver && !FsdChestInteraction.SilverSafe || entry.CapacityBlocked)
            return OpStatus.PolicySkipped;
        if (facts.PlayerDead || facts.Evidence is not { Available: true } evidence) return OpStatus.Running;
        if (entry.SeenSequence != evidence.RefreshSequence)
        {
            Claim = MoveClaim.To(Priority, entry.Position);
            return OpStatus.Running;
        }
        if (!entry.Object.IsTargetable) return OpStatus.Running;
        // Charge only time spent controlling movement after an actual dispatch.
        if (_attempted && !facts.InCombat)
            _elapsed += authority.HeldDt;
        if (_elapsed >= 8f)
        {
            entry.InteractionTimedOut = true;
            return OpStatus.PolicySkipped;
        }
        if (_elapsed >= 4f && !_sideReached)
        {
            var delta = facts.PlayerPosition - entry.Position;
            delta.Y = 0;
            _side ??= entry.Position + (delta.LengthSquared() < 0.01f
                ? Vector3.UnitX : Vector3.Normalize(new Vector3(-delta.Z, 0, delta.X)));
            var remaining = _side.Value - facts.PlayerPosition;
            remaining.Y = 0;
            if (remaining.LengthSquared() > 0.3f * 0.3f && _elapsed < 6f)
            {
                Claim = MoveClaim.To(Priority, _side.Value, 0.3f);
                return OpStatus.Running;
            }
            _sideReached = true;
        }
        var range = native.ChestRange;
        if (_elapsed >= 2f) range = new(Math.Min(range.Radius, 1.25f));
        var target = new ChestTargetVerb(entry.Object.GameObjectId, entry.Position, range);
        Claim = new(Priority, target);
        if (authority.MaskedDt > 0 || arrived != target) return OpStatus.Running;
        var overcap = native.ResolveChestOvercap(entry);
        if (overcap == ChestOvercapProgress.PolicySkipped) return OpStatus.PolicySkipped;
        if (overcap == ChestOvercapProgress.Waiting)
        {
            _attempted = _sideReached = false;
            _side = null;
            _elapsed = 0;
            return OpStatus.Running;
        }
        if (overcap == ChestOvercapProgress.Ready &&
            !(ledger.LastDispatch is { } previous && previous.Kind == entry.Kind && previous.EntityId != entityId &&
              now - previous.DispatchedAtUtc <= FloorChestLedger.ReplyWindow) &&
            native.DispatchChest(entry.Object, entry.Kind, now, ref entry.LastDispatch))
        {
            _attempted = true;
            ledger.LastDispatch = new(entry.Kind, entityId, now);
        }
        return OpStatus.Running;
    }
}
