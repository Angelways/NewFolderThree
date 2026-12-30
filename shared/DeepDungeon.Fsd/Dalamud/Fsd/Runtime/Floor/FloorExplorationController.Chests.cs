using System;
using System.Numerics;
using DeepDungeon.Fsd.Dalamud.Coord;
using DeepDungeon.Fsd.Dalamud.Runtime.Helpers;
using DeepDungeon.Fsd.Dalamud.Runtime.Navigation;
using PreEcho;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Floor;

internal sealed partial class FloorExplorationController
{
    private const int ChestNavigationFailureLimit = 2;
    private const float ChestNavigationStallSeconds = 12f;
    // Normal flat-floor chests open reliably even at YOffset=-7m (gap ~7.0m).
    // Only genuinely elevated ledge chests (e.g. PoTD F164 y=+1.3m with YOffset=-7m -> gap ~8.3m) exceed server vertical reach.
    private const float ChestMaxServerVerticalGap = 7.6f;
    private const float ChestSurfaceFallbackDelaySeconds = 1.5f;
    private const float ChestSurfaceSafetyRadius = 14f;

    private readonly ChestAttempts _bandedAttempts = new();
    // The selected site can change before a dispatched item resolves.
    private (PendingFloorItemUse Request, SiteWorkToken Token, ObjectiveSite Site)? _reliefOrigin;
    private GroundPullHeight? _chestGroundHeight;
    private ulong _chestGroundTargetId;
    private long _chestGroundStartedAt;

    private void ReleaseChestGroundHeight()
    {
        if (_chestGroundHeight is { } session)
        {
            _chestGroundHeight = null;
            _chestGroundTargetId = 0;
            _chestGroundStartedAt = 0;
            try { session.Restore(); } catch { }
        }
    }

    private WorkResult WorkChest(in ObjectiveSite site, Vector3 player, FloorObjectEvidenceSnapshot? evidence,
        TravelProgress travel, float dt, DateTime now)
    {
        var floor = _siteSearch!.Floor;
        var ledger = floor.ChestLedger;
        var nav = _navigation!;
        ChestEntry? entry = null;
        if (site.Kind == ObjectiveSiteKind.BandedHoard)
        {
            if (floor.HoardProjection.Fact == HoardFact.Acquired)
            {
                ReleaseChestGroundHeight();
                return WorkResult.Completed;
            }
        }
        else
        {
            if (!ledger.Entries.TryGetValue((uint)site.ActorId, out entry))
            {
                ReleaseChestGroundHeight();
                return new(SiteWorkOutcome.Cancelled);
            }
            if (entry.Resolved)
            {
                ReleaseChestGroundHeight();
                return WorkResult.Completed;
            }
            if (entry.CapacityBlocked || entry.Kind == FloorChestKind.Silver && !FsdChestInteraction.SilverSafe)
            {
                ReleaseChestGroundHeight();
                return new(SiteWorkOutcome.PolicySkipped);
            }
        }

        var attempts = entry?.Attempts ?? _bandedAttempts;
        float timeout = site.IncidentalHoard ? 10f : entry == null ? ChestAttempts.Limit : 8f;
        FloorObjectEvidence? seen = null;
        if (evidence is { Available: true })
        {
            if (entry != null && entry.SeenSequence == evidence.RefreshSequence) seen = entry.Object;
            if (entry == null && evidence.BandedChests.Count > 0) seen = evidence.BandedChests[0];
        }
        if (seen is not { IsTargetable: true } target)
        {
            ReleaseChestGroundHeight();
            var point = entry?.Position ?? floor.ObservedBandedChest?.Position ?? floor.ExactHoardPosition ?? site.Position;
            var approach = nav.GoTo(point, entry == null ? 3f : _chests!.Range.Radius);
            if (travel.Observe(approach, dt, ChestNavigationFailureLimit, Vector3.Distance(player, point),
                    stallThresholdSeconds: ChestNavigationStallSeconds) is { } reason)
                return WorkResult.Failed(reason);
            if (approach.Arrived && !approach.HazardIntervening && (attempts.MissingSeconds += dt) >= (site.IncidentalHoard ? 10f : ChestAttempts.Limit))
                return WorkResult.Failed(FailureKind.ObservationUnavailable);
            return approach.Arrived ? WorkResult.Wait("chest-observation", attempts.MissingSeconds)
                : WorkResult.Travel(travel);
        }

        attempts.MissingSeconds = 0;
        if (attempts.ReplySeconds >= timeout)
        {
            ReleaseChestGroundHeight();
            return WorkResult.Failed(FailureKind.InteractionUnconfirmed);
        }
        var receipt = _chests!.Approach(nav, target, attempts);
        if (travel.Observe(receipt, dt, ChestNavigationFailureLimit, Vector3.Distance(player, target.Position),
                stallThresholdSeconds: ChestNavigationStallSeconds) is { } failed)
        {
            ReleaseChestGroundHeight();
            return attempts.AlternateFrom.HasValue && failed == FailureKind.Unreachable
                ? WorkResult.Failed(FailureKind.InteractionUnconfirmed)
                : WorkResult.Failed(failed, receipt.Exhaustion);
        }

        bool pending = _chests.Awaiting(attempts);
        if (!receipt.Arrived || receipt.HazardIntervening || MechanicExecutionState.ActionsBlocked)
        {
            ReleaseChestGroundHeight();
            return pending ? WorkResult.Wait("chest-reply", attempts.ReplySeconds, true) : WorkResult.Travel(travel);
        }

        // Raised-ledge chest fallback under negative Y-axis offset (e.g. PoTD F164 ledge chest at y=+1.3m with YOffset=-7m):
        // Never interfere with normal flat-floor chests (server gap ~7.0m opens fine without surfacing).
        // Only if the server vertical gap exceeds 7.6m AND normal interaction has already gone unanswered,
        // briefly surface when completely safe; otherwise keep normal interaction/timeout untouched.
        float configuredYOffset = CombatPositionNavigation.ConfiguredYOffset;
        bool needsGroundSurface = CombatPositionNavigation.HasYOffset(configuredYOffset) &&
            attempts.ReplySeconds >= ChestSurfaceFallbackDelaySeconds &&
            MathF.Abs(target.Position.Y - (player.Y + configuredYOffset)) > ChestMaxServerVerticalGap;
        if (needsGroundSurface)
        {
            bool safeToSurface = !_normalActivity.InCombat &&
                CombatTargetingHelpers.PickNearestHostile(ChestSurfaceSafetyRadius, out _) == null;
            if (!safeToSurface)
            {
                ReleaseChestGroundHeight();
            }
            else if (_chestGroundHeight == null && !GroundPullHeight.Suspended && Service.LocalPlayer is { IsDead: false } lp)
            {
                try
                {
                    _chestGroundTargetId = target.GameObjectId;
                    _chestGroundStartedAt = Environment.TickCount64;
                    _chestGroundHeight = GroundPullHeight.Begin(player, lp.GameObjectId, ReleaseChestGroundHeight);
                    return WorkResult.Wait("chest-y-surface", 0f, true);
                }
                catch
                {
                    ReleaseChestGroundHeight();
                }
            }
            else if (_chestGroundHeight != null)
            {
                if (_chestGroundTargetId != target.GameObjectId || Environment.TickCount64 - _chestGroundStartedAt > 4000)
                {
                    ReleaseChestGroundHeight();
                }
                else
                {
                    _chestGroundHeight.Renew();
                    if (!_chestGroundHeight.Observed && Environment.TickCount64 - _chestGroundStartedAt < 250)
                        return WorkResult.Wait("chest-y-surface", 0f, true);
                }
            }
        }
        else
        {
            ReleaseChestGroundHeight();
        }

        if (entry != null)
        {
            var before = ItemUse.Pending;
            var relief = ResolveCoordChestOvercap(entry);
            if (before == null && ItemUse.Pending is { } request)
                _reliefOrigin = (request, _executing, site);
            if (relief == ChestOvercapProgress.PolicySkipped)
            {
                ReleaseChestGroundHeight();
                return new(SiteWorkOutcome.PolicySkipped);
            }
            if (relief == ChestOvercapProgress.Waiting)
            {
                // A dispatched item has its own confirmation and retry policy.
                if (ItemUse.Pending != null) return WorkResult.Wait("inventory-change", protect: true);
                entry.InventoryWait += dt;
                if (DungeonId == 3 && entry.Kind == FloorChestKind.Silver && entry.InventoryWait >= 8f)
                {
                    ReleaseChestGroundHeight();
                    return WorkResult.Failed(FailureKind.InventoryUnconfirmed);
                }
                return entry.InventoryWait >= ChestAttempts.Limit
                    ? WorkResult.Failed(FailureKind.InventoryUnconfirmed)
                    : WorkResult.Wait("inventory-dispatch", entry.InventoryWait, true);
            }
            if (ledger.LastDispatch is { } last && last.Kind == entry.Kind && last.EntityId != entry.EntityId &&
                now - last.DispatchedAtUtc <= FloorChestLedger.ReplyWindow) return WorkResult.Wait("prior-chest-reply");
        }

        if (!_chests.RetryDue(attempts, now))
            return WorkResult.Wait(pending ? "chest-reply" : "chest-retry", attempts.ReplySeconds, pending);
        if (_chests.TryDispatch(target, entry?.Kind, now, attempts, evidence!.RefreshSequence, ledger, site.IncidentalHoard) || pending)
            return WorkResult.Wait(attempts.LastBlock ?? "chest-reply", attempts.ReplySeconds, true);
        attempts.BlockedSeconds += dt;
        if (attempts.BlockedSeconds >= ChestAttempts.Limit)
        {
            ReleaseChestGroundHeight();
            return WorkResult.Failed(FailureKind.Blocked);
        }
        return WorkResult.Wait(attempts.LastBlock ?? "chest-dispatch", attempts.BlockedSeconds);
    }
}
