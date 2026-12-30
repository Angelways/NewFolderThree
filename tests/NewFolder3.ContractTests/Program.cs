using System.Numerics;
using System.Text.Json;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Runtime;
using PreEcho.Geometry;
using PreEcho;

namespace NewFolderThree;

internal static class Program
{
    public static int Main()
    {
        int passed = 0;
        passed += Run("y-axis-movement-packets", YAxisPacketTests.Run);
        passed += Run("detailed-map-host-options-no-service", TestDetailedMapHostOptionsNoService);
        passed += Run("catalog-manager-no-http-when-unavailable", TestCatalogManagerNoHttpWhenUnavailable);
        passed += Run("local-manifest-identity", TestLocalManifestIdentity);
        passed += Run("full-save-replacement", TestFullSaveReplacement);
        passed += Run("normal-summit-progression", TestNormalSummitProgression);
        passed += Run("normal-summit-retry-timing", TestSummitRetryTiming);
        passed += Run("current-duty-continuation-floor-routing", TestCurrentDutyContinuationFloorRouting);
        passed += Run("potd-speed-floor-gate", TestPotdSpeedFloorGate);
        passed += Run("pt99-platform-edge", TestPt99PlatformEdge);
        passed += Run("deep-dungeon-movement-scope", TestDeepDungeonMovementScope);
        passed += Run("potd-machinist-action-block", TestPotdMachinistActionBlock);
        passed += Run("rsr-machinist-action-control", TestRsrMachinistActionControl);
        passed += Run("boss-pull-on-idle-boss-floor", TestBossPullTimer);
        passed += Run("stable-passage-room-routing", TestStablePassageRoomRouting);
        passed += Run("hoh-open-floor-safety-policy", TestHohOpenFloorSafetyPolicy);
        passed += Run("eureka-orthos-farming-compatibility", TestEurekaOrthosFarmingCompatibility);
        passed += Run("pt-silver-chest-overcap", TestPtSilverChestOvercap);
        passed += Run("blind-hoard-probe-merge", TestBlindHoardProbeMerge);
        passed += Run("free-blind-search-policy", TestFreeBlindSearchPolicy);
        passed += Run("boss-approach-preparation", TestBossApproachPreparation);
        passed += Run("bundled-offline-detailed-maps", TestBundledOfflineDetailedMaps);
        passed += Run("aetherpool-exchange-and-relic-policies", TestAetherpoolExchangeAndRelicPolicies);
        passed += Run("failure-recovery-and-exit-policies", TestFailureRecoveryAndExitPolicies);
        passed += Run("free-exploration-external-and-dual-save", TestFreeExplorationExternalAndDualSave);
        passed += Run("eureka-orthos-travel-and-job-policy", TestEurekaOrthosTravelAndJobPolicy);
        passed += Run("hoard-hazard-avoidance-priority", TestHoardHazardAvoidancePriority);
        passed += Run("potion-continuous-low-hp", TestContinuingLowHp);
        passed += Run("orthos-scathe-replay", TestOrthosScatheReplay);
        passed += Run("orthos-scathe-scope", TestOrthosScatheScope);
        passed += Run("entrance-npc-facing", TestEntranceFacing);
        passed += Run("entrance-before-npc-work", TestEntranceBeforeNpcWork);
        passed += Run("live-potion-threshold", TestLivePotionThreshold);
        passed += Run("orthos-60-swipe-replay", TestOrthosSwipeTiming);
        passed += Run("orthos-hoard-mode", TestOrthosHoard);
        passed += Run("orthos-item-budget", TestOrthosBudget);
        passed += Run("orthos-stock-and-boss-reserve", TestOrthosClone);
        passed += Run("orthos-fortune-and-raising", TestOrthosSetup);
        passed += Run("spatial-join-corner-advance", TestSpatialJoinCornerAdvance);
        passed += Run("orthos-ymir-pull-allowed", TestOrthosYmirPullAllowed);
        passed += Run("detailed-map-sync-policy", TestDetailedMapSyncPolicy);
        passed += Run("duty-terrain-large-aoe-dodge", TestDutyTerrainLargeAoeDodge);
        passed += Run("evidence-instance-context-projection", TestEvidenceInstanceContextProjection);
        passed += Run("deep-dungeon-machinist-smart-aoe-and-rotation", TestDeepDungeonMachinistRotation);
        passed += Run("auto-food-threshold-and-gates", TestAutoFoodPolicy);
        passed += Run("pt90-knockback-prevention-and-awaiting-displacement-failsafe", TestPt90KnockbackPreventionAndAwaitingDisplacementFailsafe);
        Console.WriteLine($"NewFolderThree contract tests: {passed} passed");
        return 0;
    }

    private static void TestDutyTerrainLargeAoeDodge()
    {
        var now = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var bounds = new ArenaBoundsSquare(30);
        var arenaCenter = new WPos(0, 0);

        // 1. ArenaSegmentLegal must not act as an invisible wall on UsesDutyTerrain floors,
        //    while preserving strict bounds enforcement on boss arenas.
        var dutySnap = new EncounterPlanningSnapshot(
            1107, 0, 0, now, default, 0, false, false, arenaCenter, bounds,
            [new EncounterHazard(new SDCircle(new WPos(8, 0), 30), now.AddSeconds(7.5), EncounterHazardKind.Impact, 1)],
            [], [], [])
        { UsesDutyTerrain = true };
        var bossSnap = dutySnap with { UsesDutyTerrain = false };

        Assert(EncounterGeometry.GeometryLegal(dutySnap, new(29, 0), new(35, 0)),
            "UsesDutyTerrain must allow escaping across the +/-30m local window crop.");
        Assert(!EncounterGeometry.GeometryLegal(bossSnap, new(29, 0), new(35, 0)),
            "Boss arenas (UsesDutyTerrain == false) must still enforce ArenaBounds.");

        // 2. Planning out of a 30m High Voltage circle that crosses the +/-30m LocalBounds edge
        //    must produce a complete zero-hit route whose handoff steps pass NavigationPlanner.CanStart.
        var grid = new OpenTestGrid(new(-80, -80), 0.5f, 320, 320);
        var planner = new NavigationPlanner();
        var start = new Vector2(7, 0);
        var hvRoute = planner.Plan(new NavigationRequest(now, start, start, NavigationFollower.Arrival, 6f, grid, dutySnap)
        {
            IntervalBudget = null,
            Observation = new NavigationObservation(start, Vector2.Zero, now, default)
        }, CancellationToken.None);
        Assert(hvRoute.Kind == EncounterRouteKind.Ready && hvRoute.Complete && hvRoute.PredictedHits == 0,
            $"High Voltage (30m) dodge must succeed cleanly (got kind={hvRoute.Kind}, complete={hvRoute.Complete}, hits={hvRoute.PredictedHits}, reason={hvRoute.Reason}).");
        var follower = new NavigationFollower();
        follower.Adopt(hvRoute);
        var crossingObs = new NavigationObservation(new(29.8f, 0), new(6, 0), now.AddSeconds(3.8), default);
        var crossingCmd = new NavigationCommand(NavigationCommandKind.Move, new(39f, 0));
        Assert(NavigationPlanner.CanStart(hvRoute, crossingObs, crossingCmd, dutySnap, grid, 6f, 0.1, dutySnap),
            "CanStart must accept an escape step crossing the +/-30m LocalBounds edge on UsesDutyTerrain.");

        // 3. Planning out of an 8-40m Ring Cannon donut when the caster's inner safe circle lies near/past LocalBounds.
        var donutCenter = new WPos(34, 0);
        var donutSnap = new EncounterPlanningSnapshot(
            1107, 0, 0, now, default, 0, false, false, arenaCenter, bounds,
            [new EncounterHazard(new SDDonut(donutCenter, 8, 40), now.AddSeconds(4.0), EncounterHazardKind.Impact, 2)],
            [], [], [])
        { UsesDutyTerrain = true };
        var donutStart = new Vector2(20, 0);
        var donutRoute = planner.Plan(new NavigationRequest(now, donutStart, donutStart, NavigationFollower.Arrival, 6f, grid, donutSnap)
        {
            IntervalBudget = null,
            Observation = new NavigationObservation(donutStart, Vector2.Zero, now, default)
        }, CancellationToken.None);
        Assert(donutRoute.Kind == EncounterRouteKind.Ready && donutRoute.Complete && donutRoute.PredictedHits == 0,
            $"Ring Cannon (8-40m) dodge must reach the inner safe circle even across LocalBounds (got kind={donutRoute.Kind}, complete={donutRoute.Complete}, hits={donutRoute.PredictedHits}, reason={donutRoute.Reason}).");
    }

    private sealed class OpenTestGrid(Vector2 origin, float pixel, int width, int height) : INavigationGrid
    {
        public int Width => width;
        public int Height => height;
        public (int x, int y) WorldToGrid(Vector3 point) =>
            ((int)MathF.Floor((point.X - origin.X) / pixel), (int)MathF.Floor((point.Z - origin.Y) / pixel));
        public Vector3 GridToWorld(int x, int y) =>
            new(origin.X + (x + 0.5f) * pixel, 0, origin.Y + (y + 0.5f) * pixel);
        public bool IsFree(int x, int y) => (uint)x < (uint)width && (uint)y < (uint)height;
        public bool CanStand(Vector3 position)
        {
            var (x, y) = WorldToGrid(position);
            return IsFree(x, y);
        }
        public bool HasStopClearance(Vector3 position) => CanStand(position);
        public bool CanTraverse(Vector3 from, Vector3 to) => CanStand(from) && CanStand(to);
    }

    private static void TestOrthosYmirPullAllowed()
    {
        foreach (FarmingMode mode in Enum.GetValues<FarmingMode>())
        {
            Assert(MobPullPolicy.CanInitiate(mode, 3, 45, 12183),
                $"Orthos Ymir (12183) must be allowed in EO mode {mode}.");
            Assert(!MobPullPolicy.CanInitiate(mode, 3, 45, 12185),
                $"Orthos Drake (12185) must remain excluded in EO mode {mode}.");
        }
        Assert(MobPullPolicy.CanInitiate(null, 3, 45, 12183),
            "Orthos Ymir (12183) must be allowed when mode is unspecified.");
        Assert(!OrthosPullPolicy.IsHeavyEnemy(12183),
            "Orthos Ymir (12183) must not be classified as a heavy enemy.");
    }

    private static void TestDetailedMapSyncPolicy()
    {
        Assert(DetailedMapCatalogManager.SuccessfulCheckCooldown == TimeSpan.FromHours(6),
            "Detailed-map update cooldown must be 6 hours.");

        string configRoot = Path.Combine(Path.GetTempPath(), $"nf3-sync-{Guid.NewGuid():N}");
        try
        {
            string pt31 = DetailedMapScenarioCatalog.PilgrimsTraverse31To40.Key;
            string pt31Root = Path.Combine(configRoot, "DetailedMapCatalogs", pt31);
            Directory.CreateDirectory(pt31Root);
            File.WriteAllText(Path.Combine(pt31Root, "check-state.json"),
                JsonSerializer.Serialize(new { lastSuccessfulCheckUtc = DateTime.UtcNow, latestEtag = "\"test\"" }));

            var requested = new List<string>();
            var gate = new TaskCompletionSource<System.Net.Http.HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new RecordingHttpHandler(uri =>
            {
                requested.Add(uri.AbsolutePath);
                return gate.Task;
            });
            var options = new DetailedMapHostOptions(
                new Uri("https://example.invalid/catalog/"),
                contributesAnonymousEvidence: false,
                deleteCatalogsWhenDisabled: false,
                supportsControlledPtSurvey: false);
            string bundledRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "DetailedMaps"));
            using var manager = new DetailedMapCatalogManager(configRoot, options, handler,
                Directory.Exists(bundledRoot) ? bundledRoot : null);

            if (Directory.Exists(bundledRoot))
            {
                manager.Update(true, pt31, false);
                Assert(requested.Count == 0, "Normal Update must respect the 6-hour cooldown after switching scenarios.");
            }

            Assert(manager.RetryUpdate(true, pt31, false),
                "RetryUpdate must start an immediate check after switching scenarios even within cooldown.");
            Assert(manager.RetryUpdate(true, pt31, false),
                "RetryUpdate must report true while the same scenario check is already in flight.");
            Assert(!manager.RetryUpdate(true, DetailedMapScenarioCatalog.PilgrimsTraverse21To30.Key, false),
                "RetryUpdate must report false when switching to another scenario while a check is in flight.");

            gate.SetResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotModified));
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline && requested.Count == 0)
                Thread.Sleep(10);
            Assert(requested.Count == 1 && requested[0].EndsWith($"/{pt31}/latest.json", StringComparison.Ordinal),
                $"Expected one request for {pt31}/latest.json, got: {string.Join(", ", requested)}");
        }
        finally
        {
            if (Directory.Exists(configRoot)) Directory.Delete(configRoot, recursive: true);
        }
    }

    private sealed class RecordingHttpHandler(Func<Uri, Task<System.Net.Http.HttpResponseMessage>> respond)
        : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            respond(request.RequestUri!);
    }

    private static void TestSpatialJoinCornerAdvance()
    {
        var t0 = new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc);
        var p0 = new Vector2(0f, 0f);
        var p1 = new Vector2(5f, 0f);
        var p2 = new Vector2(5f, 5f);
        var p3 = new Vector2(10f, 5f);
        var spatialRoute = new EncounterRoute(
            1, t0, EncounterRouteKind.Ready,
            [new(p0, 0), new(p1, 0), new(p2, 0), new(p3, 0)],
            0, 0, 0, "test")
        {
            PlanResult = NavigationPlanResult.SpatialPath,
            Timed = false
        };

        var follower = new NavigationFollower();
        follower.Adopt(spatialRoute);

        // Standing 0.0025m from intermediate corner P1 must advance to P2 instead of deadlocking on P1.
        var nearP1 = new NavigationObservation(new(p1.X - 0.00247f, p1.Y + 0.0004f), Vector2.Zero, t0, default);
        var cmd = follower.Step(nearP1, new SpatialJoin(new(p1.X, 0, p1.Y), 1, AtVertex: true));
        Assert(cmd.Kind == NavigationCommandKind.Move && Vector2.Distance(cmd.Target, p2) < 1e-4f && follower.Index == 1,
            $"Expected Move(P2) when standing inside P1 vertex deadzone, got {cmd.Kind}({cmd.Target}) idx={follower.Index}.");

        // Standing within 0.005m of a mid-segment projection must advance toward segment end P2.
        follower.Reset();
        follower.Adopt(spatialRoute);
        var proj = new Vector2(5f, 1.5f);
        var nearProj = new NavigationObservation(new(proj.X + 0.005f, proj.Y), Vector2.Zero, t0, default);
        var cmdProj = follower.Step(nearProj, new SpatialJoin(new(proj.X, 0, proj.Y), 2, AtVertex: false));
        Assert(cmdProj.Kind == NavigationCommandKind.Move && Vector2.Distance(cmdProj.Target, p2) < 1e-4f,
            $"Expected Move(P2) when standing inside mid-segment projection deadzone, got {cmdProj.Kind}({cmdProj.Target}).");

        // Standing outside arrival tolerance (0.5m) still steers toward P1.
        follower.Reset();
        follower.Adopt(spatialRoute);
        var farFromP1 = new NavigationObservation(new(p1.X - 0.5f, p1.Y), Vector2.Zero, t0, default);
        var cmdFar = follower.Step(farFromP1, new SpatialJoin(new(p1.X, 0, p1.Y), 1, AtVertex: true));
        Assert(cmdFar.Kind == NavigationCommandKind.Move && Vector2.Distance(cmdFar.Target, p1) < 1e-4f,
            $"Expected Move(P1) when 0.5m away from P1, got {cmdFar.Kind}({cmdFar.Target}).");

        // Timed routes (AOE dodging) must never skip early even if SpatialJoin is supplied.
        var timedRoute = spatialRoute with { Timed = true };
        follower.Reset();
        follower.Adopt(timedRoute);
        var cmdTimed = follower.Step(nearP1, new SpatialJoin(new(p1.X, 0, p1.Y), 1, AtVertex: true));
        Assert(cmdTimed.Kind == NavigationCommandKind.Move && Vector2.Distance(cmdTimed.Target, p1) < 1e-4f,
            $"Timed route must not skip P1 early, got {cmdTimed.Kind}({cmdTimed.Target}).");
    }

    private static void TestOrthosSwipeTiming()
    {
        // EO 60, 2026-12-16. Two patterns straddling a raise. Both delivered zero animation locks.
        Replay([-102.02f, 77.97f, 167.98f, -12.02f, -12.02f, 167.98f, 77.97f, -102.02f],
            [31872, 31871, 31870, 31868, 31870], 0,
            new() { [2] = new(-598.49f, -299.06f), [5] = new(-599.97f, -298.51f) });
        float[] pattern = [1.32f, -178.68f, -88.67f, 91.32f, 1.32f, -178.68f, -88.67f, 91.32f];
        uint[] hits = [31872, 31871, 31870, 31869, 31870, 31871, 31870, 31868];
        Replay(pattern, hits, 0, new() { [4] = new(-588.4f, -290.1f), [8] = new(-593.1f, -305.8f) });
        Replay(pattern, hits, 2.1f, new(), late: true);

        static void Replay(float[] angles, uint[] hits, float animationLock, Dictionary<int, WPos> unsafePoints, bool late = false)
        {
            var context = new EncounterContext();
            var actors = new EncounterActors();
            Vector3 center = new(-600, 0, -300.008f);
            actors.Add(new(1, 0) { IsAlly = true, InCombat = true });
            actors.Add(new(2, 0x3DA1) { IsTargetable = true, InCombat = true, Position = center });
            var start = DateTime.UnixEpoch;
            void Frame(DateTime now, params EncounterEvent[] events) =>
                context.Update(new(now, 1104, 902, 1, 2, [1], actors) { Events = events });
            Frame(start, new EncounterCastStarted(2, new(31872, 2, center, 0, 10.5f) { IsSpell = true }));
            for (int i = 0; i < angles.Length; i++)
            {
                ulong helper = (ulong)(10 + i);
                actors.Add(new(helper, 0x233C) { Position = center });
                Frame(start.AddSeconds(1.1 + 1.23 * i), new EncounterCastStarted(helper,
                    new(31867, helper, center, angles[i] * MathF.PI / 180, .7f) { IsSpell = true }));
            }

            var now = start.AddSeconds(10.8);
            for (int i = 0; i < hits.Length; ++i)
            {
                var remaining = context.Capture()!.Hazards;
                Assert(remaining.Length == 8 - i && remaining[0].SourceId == (ulong)(10 + i),
                    $"Preview order before swipe {i + 1}.");
                if (unsafePoints.TryGetValue(i + 1, out var point))
                    Assert(remaining[0].Shape.Distance(point) < 0, $"Replay hit {i + 1} must be unsafe.");
                if (late && i == 0) Frame(now.AddSeconds(.4));
                var observed = late && i == 0 ? now.AddSeconds(.45) : now;
                Frame(observed, new ActionResolution(2, hits[i], 1, []) { ReceivedAt = now, AnimationLock = animationLock });
                Frame(observed.AddMilliseconds(30));
                remaining = context.Capture()!.Hazards;
                Assert(remaining.Length == 7 - i, $"Exactly one preview consumed for swipe {i + 1}.");
                for (int j = 0; j < remaining.Length; ++j)
                    Assert(Math.Abs((remaining[j].Activation - now).TotalSeconds - 2.1 * (j + 1)) < .001,
                        $"Swipe {i + j + 2} must retain its interval with lock {animationLock}.");
                now = now.AddSeconds(2.06);
            }
        }
    }


    private static void TestLivePotionThreshold()
    {
        var p = new RecoveryPotionPolicy();
        bool Use(long time, int limit, bool active = false, bool casting = false) =>
            p.ShouldCheck(time, limit) && p.Due(time, 60, 100, limit, false, active, casting);
        Assert(!Use(0, 50) && Use(1, 70) && !Use(2, 60), "Live edits with unchanged HP.");
        Assert(Use(3, 80), "New threshold qualifies.");
        p.CooldownObserved(3);
        Assert(!Use(4, 80) && Use(5, 85), "Edit rechecks readiness without a 100 ms stall.");
        p.Attempted(5, true);
        Assert(!Use(6, 90) && !Use(1005, 90, true) && !Use(1006, 91, casting: true) && Use(1007, 91),
            "Edits respect action locks, active recovery and casting.");
    }


    private static void TestEntranceBeforeNpcWork()
    {
        foreach (var dungeon in DungeonCatalog.All)
        {
            uint id = dungeon.DutyDungeonId;
            Assert(dungeon.NpcDataId != 0 && dungeon.AetheryteId != 0 && dungeon.TerritoryIdOutside != 0,
                $"Dungeon {id} requires a travel destination.");
            FarmingEntryAction Decide(bool ready, bool inside, uint observed) =>
                FarmingEntryPolicy.Decide(new(ready, inside, observed, 1), id, 1, 0).Action;
            bool Travel(FarmingEntryAction action, bool reading = false, bool exchanging = false) =>
                FarmingEntryPolicy.NeedsTravel(action, dungeon.AetheryteId, reading, exchanging);
            var outside = Decide(true, false, 0);
            Assert(Travel(outside) && !Travel(outside, reading: true) && !Travel(outside, exchanging: true)
                && Travel(outside), "Travel before NPC work and after exchange, never during dialogs.");
            Assert(!Travel(Decide(false, false, 0)) && !Travel(Decide(true, true, id))
                && !Travel(Decide(true, true, id + 1)), "No travel during loading, attachment or conflict.");
        }
    }


    private static void TestEntranceFacing()
    {
        static float Rad(float degrees) => degrees * MathF.PI / 180;
        foreach (var dungeon in DungeonCatalog.All)
        {
            var npc = dungeon.EntrancePosition;
            foreach (var (offset, angle) in new (Vector3, float)[]
                { (Vector3.UnitX, 90), (-Vector3.UnitX, -90), (Vector3.UnitZ, 0), (-Vector3.UnitZ, 180) })
            {
                var player = npc - offset + Vector3.UnitY;
                float back = Rad(angle + 180);
                Assert(EntranceFacingPolicy.Decide(player, back, npc, out float turn) == EntranceFacingAction.Turn &&
                    MathF.Abs(MathF.IEEERemainder(turn - Rad(angle), MathF.Tau)) < .001f,
                    $"Dungeon {dungeon.DungeonId} should turn toward the entrance NPC.");
                Assert(EntranceFacingPolicy.Decide(player, back, npc, out _) == EntranceFacingAction.Turn &&
                    EntranceFacingPolicy.Decide(player, turn, npc, out _) == EntranceFacingAction.Interact,
                    "A turn request cannot stand in for observed alignment.");
                Assert(EntranceFacingPolicy.Decide(player, turn, npc - 2 * offset, out _) == EntranceFacingAction.Turn,
                    "Recheck the current NPC position on every attempt.");
            }
        }
        var origin = Vector3.Zero;
        Assert(EntranceFacingPolicy.Decide(origin, Rad(-179), new(.02f, 0, -1), out _) == EntranceFacingAction.Interact &&
            EntranceFacingPolicy.Decide(origin, Rad(6), Vector3.UnitZ, out _) == EntranceFacingAction.Turn,
            "Use the shortest angle across the +/- pi boundary and respect tolerance.");
        Assert(EntranceFacingPolicy.Decide(origin, 0, Vector3.UnitY, out _) == EntranceFacingAction.Wait &&
            EntranceFacingPolicy.Decide(origin, float.NaN, Vector3.UnitX, out _) == EntranceFacingAction.Wait &&
            EntranceFacingPolicy.Decide(origin, 0, new(float.NaN, 0, 1), out _) == EntranceFacingAction.Wait,
            "Invalid position, rotation or absent horizontal direction cannot authorize interaction.");
        Assert(!EntranceFacingPolicy.ShouldProceedAfterTurnAttempts(0) &&
            !EntranceFacingPolicy.ShouldProceedAfterTurnAttempts(EntranceFacingPolicy.MaxUnconvergedTurnAttempts - 1) &&
            EntranceFacingPolicy.ShouldProceedAfterTurnAttempts(EntranceFacingPolicy.MaxUnconvergedTurnAttempts),
            "Facing guard must retry up to MaxUnconvergedTurnAttempts before allowing fallback interaction.");
    }


    private static void TestOrthosScatheReplay()
    {
        // EO93, 16:13:12.028. Offsets of navigation samples and ARR Blizzard IV starts, in ms.
        int[] moves = [25,151,1132,1333,1384,2113,2314,2364,2992,3193,3243,3344,3972,4173,4224,4399,
            5103,5304,5430,5480,5556,5606,6084,6285,6336,6964,7115,7190,7240,7316,7819,7970,8020,8070,
            8147,9003,9078,9154,9254,10009,10135,10362,11117,11319,11369,11973,12098,12224,12324,12851];
        int[] starts = [2007,2586,2762,3465,3616,4395,4621,4747,5652,5828,6004,6558,6734,7337,
            7538,7713,8192,8369,8498,8972,9375,9703,10584,10760,11591,11741,12446,12646];
        var policy = new OrthosScathePolicy();
        int count = 0;
        int nextGcd = 0;
        for (int ms = 0; ms <= 12851; ms++)
        {
            bool active = policy.Update(ms, 3, 93, 25, 42, moves.Contains(ms));
            if (starts.Contains(ms))
                Assert(active && OrthosScathePolicy.CompetesWithScathe(3576), $"Guard Blizzard IV at {ms} ms.");
            if (active && policy.CanAttempt(ms, false, ms >= nextGcd))
            {
                policy.Attempted(ms, true);
                nextGcd = ms + 2500;
                count++;
            }
        }
        Assert(count == 6, "Keep casting Scathe on simulated ready GCDs through brief stops.");
        Assert(policy.Update(14350, 3, 93, 25, 42, false) && !policy.Update(14351, 3, 93, 25, 42, false),
            "Return the rotation exactly 1.5 s after the last retreat.");
    }

    private static void TestOrthosScatheScope()
    {
        var p = new OrthosScathePolicy();
        Assert(!p.Update(0, 3, 93, 25, 42, false), "Ordinary combat alone must not take over.");
        Assert(!p.Update(1, 3, 92, 25, 42, true) && !p.Update(2, 3, 99, 25, 42, true) &&
            !p.Update(3, 3, 100, 25, 42, true) && !p.Update(4, 4, 93, 25, 42, true) &&
            !p.Update(5, 3, 93, 31, 42, true) && !p.Update(6, 3, 93, 25, 0, true), "Restrict the scope.");
        Assert(p.Update(7, 3, 98, 25, 42, true) && !p.Update(8, 3, 98, 25, 43, false),
            "Do not transfer a reservation to another target.");
        Assert(p.Update(9, 3, 98, 25, 42, true) && !p.Update(10, 3, 97, 25, 42, false),
            "Do not transfer across floors.");
        Assert(p.Update(11, 3, 97, 25, 42, true) && !p.CanAttempt(11, true, true) &&
            !p.CanAttempt(11, false, false) && p.CanAttempt(11, false, true), "Respect busy and ready states.");
        p.Attempted(11, false);
        Assert(!p.CanAttempt(160, false, true) && p.CanAttempt(161, false, true), "Throttle a rejected cast.");
        p.Attempted(161, true);
        Assert(!p.CanAttempt(660, false, true), "Do not repeat accepted requests while native state catches up.");
        p.Reset();
        Assert(!p.CanAttempt(900, false, true) && !p.Update(901, 3, 97, 25, 42, false),
            "Stop, gaze, hold fire or unavailable target must clear the reservation.");
        Assert(p.Update(1000, 3, 97, 25, 42, true) && p.Attempted(1000, false) &&
            p.Attempted(1150, false) && !p.Attempted(1300, false) && !p.Update(2000, 3, 97, 25, 42, true) &&
            p.Update(2300, 3, 97, 25, 42, true), "Yield temporarily after repeated dispatch failures.");
        Assert(new uint[] { 156, 157, 158, 155, 7419, 16506, 7560, 2890 }.All(id =>
            !OrthosScathePolicy.CompetesWithScathe(id)), "Preserve Scathe, utility, defense, movement and other jobs.");
        Assert(OrthosAmbientCaster.IsSource(12227) && OrthosAmbientCaster.IsSource(12230) &&
            OrthosAmbientCaster.QuietSeconds(32931) == 20 && OrthosAmbientCaster.QuietSeconds(32937) == 25,
            "Keep original escape sources and quiet windows.");
    }

    private static void TestContinuingLowHp()
    {
        var p = new RecoveryPotionPolicy();
        bool ShouldUse(long ms, bool ready, uint hp = 40, bool buff = false, bool casting = false) =>
            p.Due(ms, hp, 100, 50, false, buff, casting) && ready;
        Assert(!ShouldUse(0, false) && ShouldUse(100, true), "HP remains below threshold as cooldown ends.");
        p.Attempted(100, false);
        Assert(!ShouldUse(299, true) && ShouldUse(300, true), "A rejected use retries without a new HP drop.");
        p.Attempted(300, true);
        Assert(!ShouldUse(1299, true) && !ShouldUse(1300, true, buff: true) && !ShouldUse(2300, true, casting: true)
            && !ShouldUse(2400, false) && ShouldUse(2500, true), "Re-check after locks, recovery and recast.");
        Assert(!ShouldUse(3000, true, 50) && !ShouldUse(3000, true, 0) && !ShouldUse(3000, true, 90) &&
            p.Due(3000, 95, 100, 50, true, false, false), "Strict threshold, life and PT99 exception.");
    }

    private static void TestOrthosHoard()
    {
        bool Plan(uint dungeon, int start, out FarmingPlan? plan) => FarmingPlan.TryCreate(FarmingMode.Hoard,
            SaveUse.Create, start, 1, false, true, true, true, false, out plan, out _, dungeon);
        Assert(Plan(3, 21, out var eo) && DetailedMapUsagePolicy.ScenarioKey(eo!) == "eo-21-30" &&
            !Plan(3, 31, out _) && !Plan(2, 21, out _) && Plan(4, 21, out var pt) &&
            DetailedMapUsagePolicy.ScenarioKey(pt!) == "pt-21-30", "Map scope must include dungeon.");
        var settings = new FarmingSettings { DungeonId = 3, Mode = FarmingMode.NormalSummit };
        settings.SetMode(3, FarmingMode.Hoard);
        Assert(settings.GetMode(3) == FarmingMode.Hoard && settings.GetMode(4) == FarmingMode.NormalSummit,
            "EO hoard selection must remain separate from PT.");
        settings.SetMode(3, FarmingMode.DeepProgression);
        Assert(settings.GetMode(3) == FarmingMode.DeepProgression, "Return to achievement mode.");
    }

    private static void TestOrthosBudget()
    {
        foreach (int floor in new[] { 39, 41, 61, 79, 81, 89, 91, 94, 95, 97, 98 })
        for (int n = 0; n <= 3; n++)
        {
            var stock = new ProgressionItemStock(n, n > 0);
            var s = new ProgressionItemSnapshot { Stage = ProgressionItemPolicy.Stage(floor, 100),
                RemainingMobFloors = 99 - floor, NextFloorIsMob = floor % 10 != 9 && floor != 98 };
            var attack = s with { Strength = stock };
            Assert((OrthosItemBudget.Choose(floor, attack).Item == ProgressionItem.Strength) ==
                (n == 3 || floor >= 81 && n >= 2), $"Strength {floor}/{n}");
            Assert(OrthosItemBudget.Choose(floor, attack with { PassageOpen = true }).Item == ProgressionItem.None &&
                OrthosItemBudget.AllowStrength(floor, n, true, true) == (n == 3), "Protect strength after passage.");
            bool flight = n > 0 && s.NextFloorIsMob && (floor >= 95 || floor >= 41 && n == 3);
            Assert((OrthosItemBudget.Choose(floor, s with { Flight = stock }).Item == ProgressionItem.Flight)
                == flight, $"Flight {floor}/{n}");
        }
        var heavy = new ProgressionItemSnapshot { Stage = ProgressionItemStage.Final, RemainingMobFloors = 2,
            Pressure = ProgressionFloorPressure.Single, Serenity = new(2, true) };
        Assert(OrthosItemBudget.Choose(97, heavy).Item == ProgressionItem.Serenity &&
            OrthosItemBudget.Choose(97, heavy with { NoNaturalRecovery = true, Storms = new(1,true) }).Item
                == ProgressionItem.Storms, "Use Storms before removing no-regen.");
        Assert(OrthosItemBudget.Choose(81, new() { ProtectionRequested=true, Steel=new(1,true) }).Item ==
            ProgressionItem.None, "No last steel for a pull.");
        // Storms is useless on F99: on regen floors require engaged & safe (allowRegenStorms=true),
        // then spend at full cap on 91-98 or when stock covers remaining mob floors, without overriding Serenity.
        var calmFinal = new ProgressionItemSnapshot { Stage = ProgressionItemStage.Final };
        Assert(OrthosItemBudget.Choose(98, calmFinal with { RemainingMobFloors = 1, Storms = new(1, true) }).Item == ProgressionItem.None &&
            OrthosItemBudget.Choose(91, calmFinal with { RemainingMobFloors = 8, Storms = new(3, true) }, allowRegenStorms: false).Item == ProgressionItem.None &&
            OrthosItemBudget.Choose(91, calmFinal with { RemainingMobFloors = 8, Storms = new(2, true) }, allowRegenStorms: true).Item == ProgressionItem.None &&
            OrthosItemBudget.Choose(91, calmFinal with { RemainingMobFloors = 8, Storms = new(3, true) }, allowRegenStorms: true).Item == ProgressionItem.Storms &&
            OrthosItemBudget.Choose(96, calmFinal with { RemainingMobFloors = 3, Storms = new(3, true) }, allowRegenStorms: true).Item == ProgressionItem.Storms &&
            OrthosItemBudget.Choose(97, calmFinal with { RemainingMobFloors = 2, Storms = new(2, true) }, allowRegenStorms: true).Item == ProgressionItem.Storms &&
            OrthosItemBudget.Choose(98, calmFinal with { RemainingMobFloors = 1, Storms = new(1, true) }, allowRegenStorms: true).Item == ProgressionItem.Storms &&
            OrthosItemBudget.Choose(98, calmFinal with { RemainingMobFloors = 1, Storms = new(1, true), PassageOpen = true }, allowRegenStorms: true).Item == ProgressionItem.None &&
            OrthosItemBudget.Choose(99, calmFinal with { RemainingMobFloors = 0, Storms = new(3, true) }, allowRegenStorms: true).Item == ProgressionItem.None &&
            OrthosItemBudget.Choose(91, calmFinal with { RemainingMobFloors = 8, NoNaturalRecovery = true, Storms = new(1, true) }, allowRegenStorms: false).Item == ProgressionItem.Storms &&
            OrthosItemBudget.Choose(97, heavy with { Storms = new(2, true) }, allowRegenStorms: true).Item == ProgressionItem.Serenity,
            "Spend regen-floor Storms only after pull & safely before F99, keeping no-regen Storms immediate.");
    }

    private static void TestOrthosClone()
    {
        var stock = new OrthosDemiclones(1, 1, 1);
        var observer = new OrthosStockObservation();
        Assert(!observer.Stable(default, 0) && !observer.Stable(stock, 600) && !observer.Stable(stock, 1000)
            && observer.Stable(stock, 1100) && !observer.Stable(default, 1200), "Reject transient inventories.");
        // Carry at least 2 demiclones into F91 (1 strongest for F99 + 1 healer/second-strongest),
        // and reserve only the single strongest (OnionKnight > Doga > Unei) for F99.
        Assert(stock.ForBoss(80) == 2 && stock.ForBoss(90) == 2 && stock.ForBoss(99) == 3 && stock.ForBoss(100) == 0 &&
            new OrthosDemiclones(0, 1, 1).ForBoss(80) == 0 &&
            new OrthosDemiclones(0, 1, 1).ForBoss(90) == 0 &&
            new OrthosDemiclones(1, 0, 1).ForBoss(90) == 0 &&
            new OrthosDemiclones(2, 0, 0).ForBoss(90) == 0 &&
            new OrthosDemiclones(0, 1, 2).ForBoss(90) == 2 &&
            new OrthosDemiclones(2, 0, 1).ForBoss(90) == 1 &&
            new OrthosDemiclones(0, 0, 1).ForBoss(90) == 0 &&
            new OrthosDemiclones(0, 1, 0).ForBoss(99) == 2 &&
            new OrthosDemiclones(1, 0, 0).ForBoss(99) == 1 &&
            new OrthosDemiclones(0, 1, 1).ForMobs(new() { Stage = ProgressionItemStage.Penultimate, Pressure = ProgressionFloorPressure.Single, RemainingMobFloors = 5 }, false, false) == 0 &&
            stock.ForMobs(new() { Stage = ProgressionItemStage.Penultimate, Pressure = ProgressionFloorPressure.Single, RemainingMobFloors = 5 }, false, false) == 2 &&
            OrthosItemBudget.SurplusClone(81, stock, false, false) == 2 &&
            OrthosItemBudget.SurplusClone(81, new(0, 1, 1), false, false) == 0 &&
            OrthosItemBudget.SurplusClone(81, new(3, 0, 0), false, false) == 1, "Keep at least 2 into F91 and 1 strongest for F99.");
        var two = new OrthosDemiclones(0, 1, 1);
        Assert(OrthosItemBudget.SurplusClone(94, two, false, false) == 0 &&
            OrthosItemBudget.SurplusClone(95, two, false, false) == 2 &&
            OrthosItemBudget.SurplusClone(95, new(1, 0, 1), false, false) == 0 &&
            OrthosItemBudget.SurplusClone(98, new(1, 0, 1), false, false) == 1 &&
            OrthosItemBudget.SurplusClone(98, new(2, 0, 0), false, false) == 1 &&
            OrthosItemBudget.SurplusClone(98, new(0, 0, 1), false, false) == 0 &&
            OrthosItemBudget.SurplusClone(98, two, true, false) == 0 &&
            OrthosItemBudget.SurplusClone(98, two, false, true) == 0, "Last floors spend surplus only.");
    }

    private static void TestOrthosSetup()
    {
        for (int f = 1; f <= 100; f++)
        {
            Assert(OrthosItemBudget.AllowFortune(f,true,false,false,false) == (f % 10 != 0 && f != 99) &&
                !OrthosItemBudget.AllowFortune(f,false,false,false,false) &&
                !OrthosItemBudget.AllowFortune(f,true,true,false,false) &&
                !OrthosItemBudget.AllowFortune(f,true,false,true,false) &&
                !OrthosItemBudget.AllowFortune(f,true,false,false,true), $"Fortune {f}");
            Assert(OrthosItemBudget.AllowRaising(f,1,FarmingMode.NormalSummit) == (f >= 81) &&
                OrthosItemBudget.AllowRaising(f,3,FarmingMode.NormalSummit) &&
                OrthosItemBudget.AllowRaising(f,1,FarmingMode.DeepProgression), $"Raising {f}");
        }
    }

    private static int Run(string name, Action test)
    {
        test();
        Console.WriteLine($"  ok  {name}");
        return 1;
    }

    private static void TestLocalManifestIdentity()
    {
        string manifestPath = Path.Combine(AppContext.BaseDirectory, ProductIdentity.InternalName + ".json");
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        JsonElement root = manifest.RootElement;
        Assert(root.GetProperty("InternalName").GetString() == ProductIdentity.InternalName,
            "Dalamud must use the local plugin identity for the config file and directory.");
        Assert(root.GetProperty("Name").GetString() == ProductIdentity.DisplayName,
            "The manifest and the plugin must have the same display name.");
        Assert(root.GetProperty("Author").GetString() == "John Smith",
            "The local manifest must retain the upstream author.");
    }

    private static void TestPt99PlatformEdge()
    {
        Vector2 approach = new(-619.25323f, -286.24844f);
        Vector2 oldWaypoint = new(-620.5f, -285f);
        var arena = Pt99Encounter.BuildArena();
        var center = Pt99Encounter.ArenaCenter;
        Assert(!arena.Contains(new WPos(oldWaypoint.X, oldWaypoint.Y) - center),
            "The live encounter must exclude the ARR waypoint from its planning rectangle.");
        var pillar = new WPos(-600, -307);
        var withPillar = Pt99Encounter.BuildArena([new Polygon(pillar, 2.57f, 64)]);
        Assert(!withPillar.Contains(new WPos(oldWaypoint.X, oldWaypoint.Y) - center)
            && !withPillar.Contains(pillar - center) && arena.Contains(pillar - center),
            "The inset must remain active while the encounter adds and removes pillar obstacles.");
        Assert(!Pt99Platform.AllowsWalk(approach, oldWaypoint, 9),
            "The ARR waypoint must be rejected before issuing the walk input.");
        Assert(!Pt99Platform.AllowsWalk(new(-619.4f, -290), new(-619.7f, -290), 9),
            "Full-speed movement must stop before a legal waypoint can carry the player over the edge.");
        Assert(!Pt99Platform.AllowsWalk(new(-618, -290), new(-619, -290), 9, .25f),
            "A slow frame must increase the projected step.");
        Assert(Pt99Platform.AllowsWalk(new(-619.9f, -290), new(-618f, -290), 9),
            "The guard must permit recovery back into the platform from the outer margin.");
        Assert(Pt99Platform.AllowsWalk(new(-615, -289), new(-619, -286), 9),
            "A waypoint inside the planning rectangle must remain available.");
    }

    private static void TestDeepDungeonMovementScope()
    {
        var state = new DeepDungeonStateSnapshot(true, true, true, 4, 99,
            DeepDungeonFloorKind.Boss, false, 0);
        foreach (uint dungeon in new uint[] { 1, 2, 3, 4 })
        {
            foreach (byte floor in new byte[] { 1, 70, 71, 80, 90, 99, 100 })
            {
                var duty = state with { DungeonId = dungeon, Floor = floor };
                Assert(DeepDungeonMovementPolicy.IsPlayable(duty),
                    $"Expected a playable floor in dungeon {dungeon} floor {floor}.");
                Assert(DeepDungeonMovementPolicy.CanForceMove(duty) == (dungeon != 3),
                    $"Unexpected force move in dungeon {dungeon} floor {floor}.");
                Assert(DeepDungeonMovementPolicy.CanPreventKnockback(duty) ==
                    (dungeon == 4 && floor is >= 71 and <= 99),
                    $"Unexpected knockback prevention scope in dungeon {dungeon} floor {floor}.");
            }
        }
        foreach (var duty in new[] { default, state with { IsInDuty = false },
            state with { IsTransitioning = true }, state with { Floor = 0 }, state with { IsValid = false } })
        {
            Assert(!DeepDungeonMovementPolicy.IsPlayable(duty) && !DeepDungeonMovementPolicy.CanPreventKnockback(duty),
                "Invalid and transitioning duties must leave both features inactive.");
        }
        foreach (uint permission in new uint[] { 96, 97, 98, 99, 1001, 1006, 1007, 1008 })
            Assert(DeepDungeonMovementPolicy.IsWalkingPermission(permission), $"Missing movement permission {permission}.");
        foreach (uint permission in new uint[] { 0, 95, 100, 1000, 1002, 1005, 1009 })
            Assert(!DeepDungeonMovementPolicy.IsWalkingPermission(permission), $"Unexpected movement permission {permission}.");
    }

    private static void TestFullSaveReplacement()
    {
        var settings = JsonSerializer.Deserialize<FarmingSettings>("{}")!;
        Assert(!settings.AutoDeleteSaveWhenFull && settings.FullSaveDeletionSlot == 1,
            "Legacy settings must leave save replacement off and default to the second slot.");
        var first = new SaveSlotSnapshot(0, false, 11, "11", "first") { RowFingerprint = "row-1" };
        var second = new SaveSlotSnapshot(1, false, 31, "31", "second") { RowFingerprint = "row-2" };
        Assert(SaveSlotReplacementPolicy.FindCandidate([first, second]) == second,
            "A full list must select the second slot by default.");
        Assert(SaveSlotReplacementPolicy.FindCandidate([first, second], 0) == first,
            "A full list must select the first slot when configured.");
        Assert(SaveSlotReplacementPolicy.IsStillEligible([first, second], first) &&
               !SaveSlotReplacementPolicy.IsStillEligible([first with { RowFingerprint = "changed" }, second], first),
            "Revalidation must use the fingerprint of the selected first slot.");
        Assert(SaveSlotReplacementPolicy.IsStillEligible([first, second with { Enterable = false }], second),
            "The reset list may change enterability of the same save.");
        Assert(!SaveSlotReplacementPolicy.IsStillEligible([first with { Empty = true }, second], second),
            "An empty slot must prevent deletion.");
        Assert(!SaveSlotReplacementPolicy.IsStillEligible([first, second with { RowFingerprint = "new save" }], second),
            "A changed save must prevent deletion.");
        Assert(SaveSlotReplacementPolicy.FindCandidate([first, second with { RowFingerprint = null }]) == null,
            "Replacement must require a readable save fingerprint.");
        Assert(SaveSlotReplacementPolicy.FindCandidate([first with { RowFingerprint = null }, second], 0) == null &&
               SaveSlotReplacementPolicy.FindCandidate([first, second], 2) == null,
            "Replacement must neither fall back to another slot nor accept an invalid selection.");
    }

    private static void TestNormalSummitProgression()
    {
        foreach (var (dungeon, first, summit) in new (uint, int, int)[] { (1, 51, 200), (2, 21, 100), (4, 71, 100) })
        {
            Assert(FarmingPlan.SummitStartFloor(dungeon) == first, "Unexpected summit start floor.");
            Assert(FarmingPlan.TryCreate(FarmingMode.NormalSummit, SaveUse.Create, first,
                1, false, false, true, true, false, out var plan, out _, dungeon),
                "Normal summit must allow the dungeon's direct start.");
            Assert(!FarmingPlan.TryCreate(FarmingMode.NormalSummit, SaveUse.Create, 1,
                1, false, false, true, true, false, out _, out _, dungeon),
                "Normal summit must not start on floor one.");

            Assert(FarmingSessionPolicy.ShouldStayAfterTerminalReward(plan!, 1, false, false),
                "A single run may finish in the terminal room after the reward is confirmed.");
            Assert(!FarmingSessionPolicy.ShouldStayAfterTerminalReward(plan!, 2, false, false) &&
                   !FarmingSessionPolicy.ShouldStayAfterTerminalReward(plan!, 1, true, false),
                "Finite multi-cycle and infinite runs must exit the terminal room.");
            Assert(!FarmingSessionPolicy.ShouldStayAfterTerminalReward(plan!, 1, false, true) &&
                   !FarmingSessionPolicy.ShouldStayAfterTerminalReward(plan! with { StopAfterFloor = summit }, 1, false, false),
                "An exit-and-pause request or an explicit stop floor must follow normal exit processing.");
            Assert(FarmingSessionPolicy.ShouldStayAfterTerminalReward(plan! with { HoldAfterClear = true }, 2, false, false),
                "An explicit hold must retain the terminal room.");

            for (int floor = first; floor <= summit; floor += 10)
            {
                var result = new FarmingAttemptResult(floor, true, false, false, false);
                var next = FarmingSessionPolicy.Decide(plan!, result);
                bool terminal = floor + 9 == summit;
                Assert(next.Error == "" && next.CountCycle == terminal && next.DeleteOwnedSave == terminal &&
                    next.NextFloor == (terminal ? first : floor + 10), "Unexpected progression after a clear.");
                Assert(FarmingSessionPolicy.ReachedStopBoundary(plan! with { StopAfterFloor = first + 9 }, result),
                    "A ten-floor validation boundary must stop the run.");
            }

            var retry = FarmingSessionPolicy.Decide(plan!, new(first + 10, false, true, false, false));
            Assert(retry is { CountCycle: false, DeleteOwnedSave: true, RecoverFailure: true } && retry.NextFloor == first,
                "A retry must return to the configured summit start.");
            var noRetry = FarmingSessionPolicy.Decide(plan! with { RestartSummitAfterFailure = false },
                new(first, false, true, false, false));
            Assert(noRetry is { CountCycle: false, DeleteOwnedSave: false, RecoverFailure: false } && noRetry.Error.Length > 0,
                "Disabling summit retry must stop on failure and preserve the save.");

            var attachedPlan = plan! with { ContinuesExistingProgress = true };
            var interrupted = FarmingSessionPolicy.Decide(attachedPlan,
                new FarmingAttemptResult(first, false, false, false, true));
            var failedAttached = FarmingSessionPolicy.Decide(attachedPlan,
                new FarmingAttemptResult(first, false, true, false, false));
            var completedAttached = FarmingSessionPolicy.Decide(attachedPlan,
                new FarmingAttemptResult(summit - 9, true, false, false, false));
            Assert(!interrupted.DeleteOwnedSave && !failedAttached.DeleteOwnedSave &&
                   !failedAttached.RecoverFailure && failedAttached.Error.Length > 0,
                "Interrupted current-duty continuation must preserve its source save.");
            Assert(completedAttached.CountCycle && !completedAttached.DeleteOwnedSave,
                "Completed current-duty continuation must preserve its source save.");
        }

        Assert(FarmingPlan.TryCreate(FarmingMode.DeepProgression, SaveUse.Create, 1,
            1, false, false, true, true, false, out var deepPlan, out _, 4),
            "DeepProgression plan creation must succeed.");
        var deepNoRetry = FarmingSessionPolicy.Decide(deepPlan!, new(1, false, true, false, false));
        Assert(deepNoRetry is { CountCycle: false, DeleteOwnedSave: false, RecoverFailure: false } && deepNoRetry.Error.Length > 0,
            "DeepProgression must stop and preserve save when ContinueOnFailure is disabled.");
        var deepRetry = FarmingSessionPolicy.Decide(deepPlan! with { ContinueOnFailure = true },
            new(1, false, true, false, false));
        Assert(deepRetry is { CountCycle: false, DeleteOwnedSave: true, RecoverFailure: true, NextFloor: 1 },
            "DeepProgression must retry from floor 1 when ContinueOnFailure is enabled.");
    }

    private static void TestSummitRetryTiming()
    {
        Assert(JsonSerializer.Deserialize<FarmingSettings>("{}")!.RestartSummitAfterFailure,
            "Existing settings must enable summit retry by default.");
        var timing = new SummitRetryTiming();
        Assert(!timing.ObserveDeath(true, 0) && !timing.ObserveDeath(true, 29_999),
            "A death shorter than 30 seconds must not trigger an exit.");
        Assert(!timing.ObserveDeath(false, 29_999) && !timing.ObserveDeath(true, 31_000) &&
               !timing.ObserveDeath(true, 60_999) && timing.ObserveDeath(true, 61_000),
            "Revival must reset the death timer, which expires at 30 continuous seconds.");
        Assert(!timing.ObserveMovementReady(true, 70_000) && !timing.ObserveMovementReady(true, 70_499) &&
               !timing.ObserveMovementReady(false, 70_499) && !timing.ObserveMovementReady(true, 71_000) &&
               !timing.ObserveMovementReady(true, 71_499) && timing.ObserveMovementReady(true, 71_500),
            "Restart must wait for 500 consecutive milliseconds of movement readiness.");
        timing.Reset();
        Assert(!timing.ObserveDeath(true, 100_000) && !timing.ObserveMovementReady(true, 100_000),
            "Suspension must discard time from before the observation gap.");
    }

    private static void TestCurrentDutyContinuationFloorRouting()
    {
        foreach (var (dungeon, maxFloor) in new (uint, int)[] { (1, 200), (2, 100), (3, 100) })
        {
            for (int floor = 1; floor <= maxFloor; floor++)
            {
                Assert(CurrentDutyContinuationPolicy.TryCreate(dungeon, floor,
                        out var continuation, out var error) && error.Length == 0,
                    $"Floor {floor} must be recognized for dungeon {dungeon}.");
                int blockStart = floor % 10 == 0 ? floor - 9 : floor - ((floor - 1) % 10);
                Assert(continuation.BlockStartFloor == blockStart &&
                       continuation.IsTenFloorBoundary == (floor % 10 == 0 && floor != maxFloor) &&
                       continuation.IsResultFloor == (floor == maxFloor) &&
                       continuation.BlockEndFloor == Math.Min(blockStart + 9, maxFloor) &&
                       continuation.RequiresSaveSlot == (blockStart + 9 < maxFloor),
                    $"Floor {floor} must route to the correct ten-floor block.");
            }
        }

        Assert(!CurrentDutyContinuationPolicy.TryCreate(4, 1, out _, out _) &&
               !CurrentDutyContinuationPolicy.TryCreate(1, 0, out _, out _) &&
               !CurrentDutyContinuationPolicy.TryCreate(2, 101, out _, out _) &&
               !CurrentDutyContinuationPolicy.TryCreate(3, 101, out _, out _),
            "Only valid floors in PotD, Heaven-on-High, and Eureka Orthos can use current-duty continuation.");

        var plan = new FarmingPlan(FarmingMode.DeepProgression, SaveUse.Create, 41, 1, false, false, true, true, false)
        { DungeonId = 1, ContinuesExistingProgress = true };
        var session = new FarmingSession(plan, continuationSlot: 0);
        Assert(session.SourceSlot == 0 && session.OwnedSlot == -1,
            "A selected slot is available for first-block pause verification before it is bound by entry.");
        session.CompleteAttempt(new(false, 51, false, false, ""), 0);
        var source = session.PrepareSource();
        var original = new SaveSlotSnapshot(0, false, 41, "第 41 層", "original") { Enterable = false };
        var unrelated = new SaveSlotSnapshot(1, false, 51, "第 51 層", "unrelated");
        Assert(!source.Observe([original, unrelated], out _, out _),
            "Matching the next floor in the other slot must not take over an unrelated save.");
        var advanced = original with { StartFloor = 51, Enterable = true };
        Assert(source.Observe([advanced, unrelated], out var resolved, out _) && resolved == advanced &&
               session.BindContinuationSave() && session.OwnedSlot == 0,
            "The selected slot must bind after advancing to the expected floor, even when the other slot has the same floor.");
    }

    private static void TestStablePassageRoomRouting()
    {
        PassageSearchPoint[] rooms = [new(1, Vector3.Zero), new(2, new Vector3(10, 0, 0))];
        var first = new PassageBeacon(10, 2009507, 4, new Vector3(6, 0, 0));
        var second = new PassageBeacon(20, 2009507, 4, new Vector3(9, 0, 0));
        var player = Vector3.Zero;
        float Distance(Vector3 position) => Vector3.Distance(player, position);

        var observed = PassageGoalPolicy.Select([second, first], rooms, Distance, _ => true);
        Assert(observed == new PassageGoal(1, first.Position, first.ActorId),
            "Distinct marked rooms must match distinct beacons and use the live position for traversal.");
        var unloaded = PassageGoalPolicy.Select([second], rooms, Distance, _ => true);
        Assert(unloaded == new PassageGoal(1, rooms[0].Position),
            "Unloading one beacon must keep the nearest marked room as the search goal.");
        var requested = PassageGoalPolicy.Select([first, second], rooms, Distance, _ => true, requestedRoom: 2);
        Assert(requested == new PassageGoal(2, second.Position, second.ActorId),
            "Manual travel to a marked room must use the beacon matched to that room.");

        player = second.Position;
        var committed = PassageGoalPolicy.Select([first with { State = 1 }, second], rooms,
            Distance, _ => true, committedActor: first.ActorId);
        Assert(committed == observed,
            "A transient beacon state must preserve an in-progress exit traversal.");
    }

    private static void TestBossPullTimer()
    {
        var timer = new BossPullTimer();
        foreach (var (dungeon, boss, terminal) in new (uint, byte, byte)[] { (1, 10, 200), (2, 10, 100), (3, 10, 100), (3, 99, 100), (4, 10, 100), (4, 99, 100) })
        {
            DeepDungeonStateSnapshot AtFloor(byte number) => new(
                true, true, true, dungeon, number, DeepDungeonFloorClassifier.Classify(dungeon, number), false, 0);

            var floor = AtFloor(boss);
            timer.Update(true, floor, false, 0);
            Assert(!timer.CanAttempt(29_999) && timer.CanAttempt(30_000),
                $"Boss pull must wait 30 seconds on floor {boss} of dungeon {dungeon}.");
            timer.Attempted(30_000);
            Assert(!timer.CanAttempt(30_999) && timer.CanAttempt(31_000), "An unavailable target may be retried.");
            timer.Attempted(31_000);
            Assert(timer.CanAttempt(36_000), "An interrupted boss pull may be retried after action confirmation times out.");
            timer.Confirmed();
            Assert(!timer.CanAttempt(60_000), "A confirmed boss pull must not be repeated on the same floor.");

            timer.Update(true, AtFloor(20), false, 60_000);
            timer.Update(true, floor, false, 60_000);
            timer.Update(true, floor, true, 70_000);
            timer.Update(true, floor, false, 80_000);
            Assert(!timer.CanAttempt(90_000), "Natural combat must cancel the pull for that floor.");
            timer.Update(true, AtFloor(terminal), false, 90_000);
            Assert(!timer.CanAttempt(120_000), "The final floor must never trigger the boss pull.");

            timer.Update(true, floor, false, 120_000);
            timer.Update(false, floor, false, 149_000);
            Assert(!timer.CanAttempt(150_000), "Stopping FSD must discard the pending pull.");
        }

        foreach (uint dungeon in new uint[] { 1, 2 })
        {
            var floor = new DeepDungeonStateSnapshot(true, true, true, dungeon, 99,
                DeepDungeonFloorClassifier.Classify(dungeon, 99), false, 0);
            timer.Update(true, floor, false, 150_000);
            Assert(!timer.CanAttempt(180_000), $"Dungeon {dungeon} must not trigger a pull on floor 99.");
        }
    }

    private static void TestPotdSpeedFloorGate()
    {
        for (int floor = 1; floor <= PotdMovementSpeedPolicy.PalaceOfTheDeadMaximumFloor; floor++)
        {
            bool expected = floor % 10 != 0 || floor == PotdMovementSpeedPolicy.PalaceOfTheDeadMaximumFloor;
            Assert(PotdMovementSpeedPolicy.IsEligibleFloor(
                    PotdMovementSpeedPolicy.PalaceOfTheDeadDungeonId, floor) == expected,
                $"Unexpected PotD speed eligibility for floor {floor}.");
        }

        for (int floor = 1; floor <= PotdMovementSpeedPolicy.HeavenOnHighMaximumFloor; floor++)
        {
            bool expected = floor % 10 != 0;
            Assert(PotdMovementSpeedPolicy.IsEligibleFloor(
                    PotdMovementSpeedPolicy.HeavenOnHighDungeonId, floor) == expected,
                $"Unexpected Heaven-on-High speed eligibility for floor {floor}.");
        }

        for (int floor = 1; floor <= PotdMovementSpeedPolicy.EurekaOrthosMaximumFloor; floor++)
        {
            Assert(PotdMovementSpeedPolicy.IsEligibleFloor(
                    PotdMovementSpeedPolicy.EurekaOrthosDungeonId, floor),
                $"Eureka Orthos speed must be eligible on all floors including floor {floor}.");
        }

        for (int floor = 1; floor <= PotdMovementSpeedPolicy.PilgrimsTraverseMaximumFloor; floor++)
        {
            Assert(PotdMovementSpeedPolicy.IsEligibleFloor(
                    PotdMovementSpeedPolicy.PilgrimsTraverseDungeonId, floor),
                $"Pilgrim's Traverse speed must be eligible on all floors including floor {floor}.");
        }

        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(0, 1) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(5, 11),
            "Unknown dungeons must not enable speed adjustment.");
        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(1, 0) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(1, 201),
            "Floors outside the PotD 1-200 range must not enable speed adjustment.");
        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(2, 0) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(2, 101),
            "Floors outside the Heaven-on-High 1-100 range must not enable speed adjustment.");
        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(3, 0) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(3, 101),
            "Out-of-range Eureka Orthos floors must not enable speed adjustment.");
        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(4, 0) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(4, 101),
            "Out-of-range Pilgrim's Traverse floors must not enable speed adjustment.");

        Assert(PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 11, 9f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(2, 91, 9f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(3, 99, 9f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(4, 99, 9f, 6f, 0.5f, true) == 9f,
            "An effective native target speed must reach navigation without applying the multiplier twice.");
        Assert(PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 11, 0f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 200, 0f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(2, 91, 0f, 0f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(3, 99, 0f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(3, 10, 0f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(4, 99, 0f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(4, 10, 0f, 6f, 0.5f, true) == 9f,
            "Without a native target speed, estimate from the base or default speed and the configured multiplier on eligible floors.");
        Assert(PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 10, 0f, 6f, 0.5f, true) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(2, 100, 0f, 6f, 0.5f, true) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(3, 99, 0f, 6f, 0.5f, false) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(4, 99, 0f, 6f, 0.5f, false) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 11, 0f, 6f, 0.5f, false) == 6f,
            "Navigation must use the unadjusted fallback speed outside active floors or when disabled.");

        var profiles = new Dictionary<uint, DeepDungeonSpeedProfile>();
        var p1 = PotdMovementSpeedPolicy.ResolveProfile(profiles, 1, true, 0.75f, true);
        var p2 = PotdMovementSpeedPolicy.ResolveProfile(profiles, 2, true, 0.75f, true);
        var p3 = PotdMovementSpeedPolicy.ResolveProfile(profiles, 3, true, 0.75f, true);
        var p4 = PotdMovementSpeedPolicy.ResolveProfile(profiles, 4, true, 0.75f, true);
        Assert(p1.Enabled && p1.SpeedAddition == 0.75f && p1.MaxAcceleration &&
               p2.Enabled && p2.SpeedAddition == 0.75f &&
               p3.Enabled && p3.SpeedAddition == 0.75f &&
               !p4.Enabled && p4.SpeedAddition == 0.5f && !p4.MaxAcceleration,
            "Dungeons 1-3 must migrate legacy speed settings while Pilgrim's Traverse starts disabled by default.");
        p1.SpeedAddition = 0.25f;
        p2.SpeedAddition = 1.25f;
        p3.SpeedAddition = 0.60f;
        p4.Enabled = true;
        p4.SpeedAddition = 0.90f;
        Assert(PotdMovementSpeedPolicy.ResolveProfile(profiles, 1, false, 0f, false).SpeedAddition == 0.25f &&
               PotdMovementSpeedPolicy.ResolveProfile(profiles, 2, false, 0f, false).SpeedAddition == 1.25f &&
               PotdMovementSpeedPolicy.ResolveProfile(profiles, 3, false, 0f, false).SpeedAddition == 0.60f &&
               PotdMovementSpeedPolicy.ResolveProfile(profiles, 4, false, 0f, false).Enabled &&
               PotdMovementSpeedPolicy.ResolveProfile(profiles, 4, false, 0f, false).SpeedAddition == 0.90f,
            "All four deep dungeons must store and read independent speed profiles.");
    }

    private static void TestPotdMachinistActionBlock()
    {
        bool policy(uint jobId, uint dungeonId, int floor, uint requestedId,
            uint adjustedId) =>
            PotdMachinistActionPolicy.ShouldBlock(
                jobId, dungeonId, floor, requestedId, adjustedId);
        Assert(policy(31, 1, 141, 2890, 2890) &&
               policy(31, 1, 199, 2890, 2890),
            "Machinist action 2890 must be blocked on eligible late PotD floors.");
        Assert(!policy(31, 1, 140, 2890, 2890) &&
               !policy(31, 1, 150, 2890, 2890) &&
               !policy(31, 1, 200, 2890, 2890) &&
               !policy(31, 1, 201, 2890, 2890),
            "The action block must exclude floor 140, every tenth floor, and floors above 200.");
        Assert(!policy(24, 1, 141, 2890, 2890) &&
               !policy(31, 2, 141, 2890, 2890) &&
               !policy(31, 1, 141, 2891, 2891) &&
               policy(31, 1, 141, 2866, 2890),
            "The block must match the machinist, PotD, and requested or adjusted action ID only.");
        Assert(policy(31, 2, 91, 2890, 2890) &&
               policy(31, 2, 99, 2890, 2890) &&
               policy(31, 2, 93, 2866, 2890),
            "Machinist action 2890 must also be blocked on Heaven-on-High floors 91-99.");
        Assert(!policy(31, 2, 90, 2890, 2890) &&
               !policy(31, 2, 100, 2890, 2890) &&
               !policy(24, 2, 91, 2890, 2890),
            "The Heaven-on-High block must exclude boundary floors and other jobs.");
    }

    private static void TestRsrMachinistActionControl()
    {
        const uint spread = RsrMachinistActionControl.SpreadShot;
        const uint scattergun = RsrMachinistActionControl.Scattergun;
        const uint crossbow = RsrMachinistActionControl.AutoCrossbow;
        const uint bioblaster = RsrMachinistActionControl.Bioblaster;
        const uint ricochet = PotdMachinistActionPolicy.BlockedActionId;
        var commands = new List<(uint Action, bool Enabled)>();
        bool crossbowAvailable = false;
        var actions = new RsrMachinistActionControl((action, enabled) =>
        {
            commands.Add((action, enabled));
            return action != crossbow || crossbowAvailable;
        });

        actions.Update(true, spread, false, 100);
        Assert(commands.SequenceEqual([(spread, false), (crossbow, false), (bioblaster, false)]),
            "An RSR run should disable the level-appropriate shot and both other AoE actions on any floor.");
        commands.Clear();
        actions.Update(true, 0, false, 500);
        Assert(commands.Count == 0, "An unavailable adjusted action must preserve the current selection.");

        crossbowAvailable = true;
        actions.Update(true, scattergun, true, 2100);
        Assert(commands.SequenceEqual([(spread, true), (scattergun, false), (crossbow, false), (ricochet, false)]),
            "Level sync must switch the suppressed shot, failed commands must retry independently, and Ricochet must follow its floor rule.");
        commands.Clear();
        actions.Update(true, scattergun, false, 2200);
        Assert(commands.SequenceEqual([(ricochet, true)]), "Leaving the restricted floor must restore only Ricochet.");

        commands.Clear();
        crossbowAvailable = false;
        actions.Update(false, 0, false, 2300);
        Assert(commands.SequenceEqual([(scattergun, true), (crossbow, true), (bioblaster, true)]),
            "Stopping FSD or switching providers must restore every currently suppressed skill.");
        commands.Clear();
        crossbowAvailable = true;
        actions.Restore(2400);
        Assert(commands.SequenceEqual([(crossbow, true)]),
            "Unloading must retry outstanding restoration and leave skills that were already restored alone.");
    }

    private static void TestDetailedMapHostOptionsNoService()
    {
        var options = new DetailedMapHostOptions(
            catalogBaseUri: null,
            contributesAnonymousEvidence: false,
            deleteCatalogsWhenDisabled: false,
            supportsControlledPtSurvey: false);
        Assert(
            !options.HasOnlineCatalogService &&
            options.CatalogBaseUri == null,
            "Null catalog URI must mean no online catalog service.");

        bool rejected = false;
        try
        {
            _ = new DetailedMapHostOptions(
                catalogBaseUri: null,
                contributesAnonymousEvidence: true,
                deleteCatalogsWhenDisabled: false,
                supportsControlledPtSurvey: false);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }

        Assert(
            rejected,
            "Anonymous evidence contribution must require an online catalog service.");
    }

    private static void TestCatalogManagerNoHttpWhenUnavailable()
    {
        string configRoot = Path.Combine(
            Path.GetTempPath(),
            $"newfolderthree-catalog-noservice-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(configRoot);
            var options = new DetailedMapHostOptions(
                catalogBaseUri: null,
                contributesAnonymousEvidence: false,
                deleteCatalogsWhenDisabled: false,
                supportsControlledPtSurvey: false);
            using var manager = new DetailedMapCatalogManager(
                configRoot,
                options,
                bundledCatalogRoot: Path.Combine(configRoot, "no-bundled-maps"));
            Assert(
                !manager.HasOnlineCatalogService,
                "Catalog manager must report no online catalog service.");

            string scenarioKey =
                DetailedMapEvidenceContract.PilgrimsTraverse21To30ScenarioKey;
            manager.Update(
                enabled: true,
                scenarioKey,
                runActive: false);
            DetailedMapCatalogStatusSnapshot status = manager.GetStatus(
                enabled: true,
                scenarioKey);
            Assert(
                status.Message == DetailedMapHostOptions.NoOnlineCatalogServiceMessage &&
                !status.Checking &&
                !status.HasValidCatalog,
                "Unavailable catalog service must surface the no-service status without checking.");

            Assert(
                !manager.TryAcquireRunSnapshot(
                    useDetailedMap: true,
                    scenarioKey,
                    out _,
                    out string detailedError) &&
                detailedError == DetailedMapHostOptions.NoOnlineCatalogServiceMessage,
                "Detailed-map acquisition must fail explicitly when no service is configured.");
            Assert(
                manager.TryAcquireRunSnapshot(
                    useDetailedMap: false,
                    scenarioKey,
                    out DetailedMapRunSnapshot palantir,
                    out string palantirError) &&
                palantir.Policy == DetailedMapRuntimePolicy.PalantirOnly &&
                palantirError.Length == 0,
                "Palantir-only acquisition must remain available without an online catalog service.");
            manager.ReleaseRunSnapshot();
        }
        finally
        {
            if (Directory.Exists(configRoot))
                Directory.Delete(configRoot, recursive: true);
        }
    }

    private static void TestHohOpenFloorSafetyPolicy()
    {
        Assert(FloorInitPlanner.SafetyPomanderSlotIndex == 0,
            "Safety pomander must map to slot 0.");
        Assert(FloorTerrainProfile.IsHohOpenFloor(2, 5) &&
               !FloorTerrainProfile.IsHohOpenFloor(2, 1) &&
               !FloorTerrainProfile.IsHohOpenFloor(2, 2) &&
               !FloorTerrainProfile.IsHohOpenFloor(1, 5) &&
               !FloorTerrainProfile.IsHohOpenFloor(4, 5),
            "Only Heaven-on-High initialization type 5 (layout 2) is an open-floor map.");

        for (int floor = 90; floor <= 99; floor++)
        {
            Assert(HohOpenFloorSafetyPolicy.AppliesToFloor(2, floor, 5, isBossFloor: false),
                $"HoH open-floor safety must apply on non-boss floor {floor}.");
            Assert(!HohOpenFloorSafetyPolicy.AppliesToFloor(2, floor, 1, isBossFloor: false) &&
                   !HohOpenFloorSafetyPolicy.AppliesToFloor(2, floor, 2, isBossFloor: false),
                $"HoH normal room layouts must not trigger open-floor safety on floor {floor}.");
        }
        Assert(!HohOpenFloorSafetyPolicy.AppliesToFloor(2, 90, 5, isBossFloor: true) &&
               !HohOpenFloorSafetyPolicy.AppliesToFloor(2, 89, 5, isBossFloor: false) &&
               !HohOpenFloorSafetyPolicy.AppliesToFloor(2, 100, 5, isBossFloor: false) &&
               !HohOpenFloorSafetyPolicy.AppliesToFloor(1, 95, 5, isBossFloor: false) &&
               !HohOpenFloorSafetyPolicy.AppliesToFloor(4, 95, 5, isBossFloor: false),
            "Boss floors, floors outside 90-99, and non-HoH dungeons must be excluded.");

        var ready = new HohOpenFloorSafetySnapshot(
            Applies: true,
            CompletedOrAbandoned: false,
            SafetyActiveOrConfirmed: false,
            PomandersAllowed: true,
            SafetyAvailable: true,
            PendingSafety: false,
            CanAttemptUse: true,
            RejectedDispatches: 0,
            ElapsedWaitMilliseconds: 0);

        Assert(HohOpenFloorSafetyPolicy.Decide(ready) == HohOpenFloorSafetyAction.DispatchSafety,
            "An eligible HoH 90-99 open floor must dispatch Safety before normal work.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { CanAttemptUse = false }) == HohOpenFloorSafetyAction.Wait,
            "Transient cast/animation lock must wait briefly before dispatching Safety.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { PendingSafety = true, CanAttemptUse = false }) == HohOpenFloorSafetyAction.Wait,
            "A pending Safety request must wait for confirmation.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { SafetyActiveOrConfirmed = true }) == HohOpenFloorSafetyAction.Continue,
            "Active or confirmed Safety must continue immediately.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { SafetyAvailable = false }) == HohOpenFloorSafetyAction.Continue,
            "Missing or unusable Safety must continue without stopping.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { PomandersAllowed = false }) == HohOpenFloorSafetyAction.Continue,
            "Item Penalty must not stall the floor flow.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { RejectedDispatches = HohOpenFloorSafetyPolicy.MaximumRejectedDispatches }) == HohOpenFloorSafetyAction.Continue,
            "Repeated dispatch failures must abandon Safety and continue the floor.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { ElapsedWaitMilliseconds = HohOpenFloorSafetyPolicy.MaximumWaitMilliseconds }) == HohOpenFloorSafetyAction.Continue,
            "Waiting past the bounded timeout must abandon Safety and continue the floor.");
        Assert(HohOpenFloorSafetyPolicy.Decide(ready with { CompletedOrAbandoned = true }) == HohOpenFloorSafetyAction.Continue,
            "Once abandoned or completed for the floor, Safety must not block again.");
    }

    private static void TestEurekaOrthosFarmingCompatibility()
    {
        Assert(FarmingPlan.SummitStartFloor(3) == 21,
            "Eureka Orthos normal summit must start on floor 21.");
        Assert(FarmingPlan.TryCreate(FarmingMode.DeepProgression, SaveUse.Create, 1,
            1, false, false, true, true, false, out var eo1, out _, 3) && eo1 != null &&
            FarmingPlan.TryCreate(FarmingMode.NormalSummit, SaveUse.Create, 21,
            1, false, false, true, true, false, out var eoSummit, out _, 3) && eoSummit != null,
            "Eureka Orthos must support DeepProgression from floor 1 and NormalSummit from floor 21.");
        Assert(!FarmingPlan.TryCreate(FarmingMode.DeepProgression, SaveUse.Create, 21,
            1, false, false, true, true, false, out _, out _, 3),
            "Eureka Orthos DeepProgression (achievement mode) must reject floor 21.");
        Assert(!FarmingPlan.TryCreate(FarmingMode.NormalSummit, SaveUse.Create, 1,
            1, false, false, true, true, false, out _, out _, 3),
            "Eureka Orthos NormalSummit must reject floor 1.");

        var settings = new FarmingSettings { DungeonId = 4, Mode = FarmingMode.Hoard };
        Assert(settings.GetMode(3) == FarmingMode.DeepProgression,
            "Eureka Orthos mode must not fall back to Pilgrim's Traverse Hoard mode.");
        settings.SetMode(3, FarmingMode.NormalSummit);
        Assert(settings.GetMode(3) == FarmingMode.NormalSummit && settings.GetMode(4) == FarmingMode.Hoard,
            "Setting Eureka Orthos mode must remain isolated from Pilgrim's Traverse mode.");
    }

    private static void TestPtSilverChestOvercap()
    {
        var tracker = new PtSilverChestOvercap();
        Assert(tracker.EvaluateWithoutReply(10, 1000, 3, hasDispatched: false, awaitingReply: false) == PtSilverChestRelief.Ready,
            "First interaction on a full incense stock must still run in case the chest awards aetherpool.");
        Assert(tracker.EvaluateWithoutReply(10, 1000, 3, hasDispatched: true, awaitingReply: true) == PtSilverChestRelief.Waiting,
            "Awaiting reply within the relief window must wait.");
        Assert(tracker.EvaluateWithoutReply(10, 1000 + PtSilverChestOvercap.ReliefWindowMilliseconds, 3, hasDispatched: true, awaitingReply: false) == PtSilverChestRelief.Skip,
            "Expiring the relief window without space must skip the chest.");
        Assert(tracker.Abandon(10) && tracker.IsAbandoned(10) &&
               tracker.Evaluate(10, 2000, 2, false, true, true) == PtSilverChestRelief.Skip,
            "An abandoned chest must remain skipped for the floor.");
        Assert(tracker.Evaluate(20, 5000, 3, false, true, true) == PtSilverChestRelief.Use &&
               tracker.Evaluate(20, 6000, 2, false, true, true) == PtSilverChestRelief.Ready,
            "Usable incense must dispatch relief and return Ready once inventory drops below 3.");
    }

    private static void TestBlindHoardProbeMerge()
    {
        var points = new[]
        {
            new BlindHoardPoint("a", 1, new Vector3(0f, 0f, 0f)),
            new BlindHoardPoint("b", 1, new Vector3(2.4f, 0f, 0f)),
            new BlindHoardPoint("c", 2, new Vector3(0.5f, 0f, 0f)),
            new BlindHoardPoint("d", 1, new Vector3(10f, 0f, 0f)),
        };
        var groups = BlindHoardProbePlanner.Build(21, points, (_, _) => true);
        Assert(groups.Count == 3, "Nearby same-room points within 2*(1.8-0.1)m must merge while different rooms stay separate.");
        var merged = groups.Single(g => g.Points.Count == 2);
        Assert(merged.Covers(merged.Position) && merged.Room == 1,
            "The merged stand position must cover all member points within 1.8m.");

        var unwalkable = BlindHoardProbePlanner.Build(21, points[..2], (_, _) => false);
        Assert(unwalkable.Count == 2, "Non-walkable candidate stands must not merge.");
    }

    private static void TestFreeBlindSearchPolicy()
    {
        Assert(FreeExplorationPolicy.TryCreate(3, 21, 50, 1, false,
                new FarmingTargets(true, true, true, false), false, false,
                out var plan, out _, blindSearchRangeEnabled: true,
                blindSearchStartFloor: 21, blindSearchEndFloor: 30, noBlindSearch: false) && plan != null,
            "Eureka Orthos free exploration with blind-search range must succeed.");
        Assert(FreeBlindSearchPolicy.AllowsBlind(plan, 25) && !FreeBlindSearchPolicy.AllowsBlind(plan, 35),
            "Blind search must only run inside the configured floor range.");
        Assert(!FreeBlindSearchPolicy.AllowsHoardTool(plan, 35, FloorInitPlanner.IntuitionPomanderSlotIndex, overflow: false) &&
               FreeBlindSearchPolicy.AllowsHoardTool(plan, 35, FloorInitPlanner.IntuitionPomanderSlotIndex, overflow: true) &&
               !FreeBlindSearchPolicy.AllowsHoardTool(plan, 35, FloorInitPlanner.SightPomanderSlotIndex, overflow: true),
            "Outside range only Intuition overflow is permitted.");

        var noBlind = plan! with { FreeRangeNoBlindSearch = true };
        Assert(!FreeBlindSearchPolicy.AllowsBlind(noBlind, 25) &&
               FreeBlindSearchPolicy.AllowsHoardTool(noBlind, 25, FloorInitPlanner.IntuitionPomanderSlotIndex, overflow: false),
            "No-blind mode disables blind probes inside the range while keeping Intuition active.");
    }

    private static void TestBossApproachPreparation()
    {
        var prep = new BossApproachPreparation();
        var t0 = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        Assert(!prep.ShouldWait(t0, beforeCombat: true, itemPending: false, casting: false, animationLocked: true),
            "Unrelated animation lock (e.g. auto-attack) without a pending item must not stall boss approach.");
        Assert(prep.ShouldWait(t0, beforeCombat: true, itemPending: true, casting: false, animationLocked: false),
            "A pending item must hold boss approach.");
        Assert(prep.ShouldWait(t0.AddMilliseconds(500), beforeCombat: true, itemPending: false, casting: false, animationLocked: true),
            "Post-item animation lock within 800ms must still wait.");
        Assert(!prep.ShouldWait(t0.AddMilliseconds(800), beforeCombat: true, itemPending: false, casting: false, animationLocked: true),
            "Post-item animation lock past 800ms must release so approach cannot stall.");
        Assert(!prep.ShouldWait(t0.AddMilliseconds(100), beforeCombat: false, itemPending: true, casting: true, animationLocked: true),
            "Entering combat must immediately clear preparation wait.");
    }

    private static void TestBundledOfflineDetailedMaps()
    {
        string configRoot = Path.Combine(Path.GetTempPath(), $"nft-offline-maps-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(configRoot);
            var options = new DetailedMapHostOptions(
                catalogBaseUri: null,
                contributesAnonymousEvidence: false,
                deleteCatalogsWhenDisabled: false,
                supportsControlledPtSurvey: false);
            using var manager = new DetailedMapCatalogManager(configRoot, options);
            Assert(!manager.HasOnlineCatalogService && manager.HasUsableDetailedMap && manager.IsOfflineDetailedMap,
                "Bundled offline maps must load and verify cryptographically without an online catalog service.");

            foreach (string key in new[]
            {
                DetailedMapScenarioCatalog.PilgrimsTraverse21To30.Key,
                DetailedMapScenarioCatalog.PilgrimsTraverse31To40.Key
            })
            {
                Assert(manager.TryAcquireRunSnapshot(true, key, out var snapshot, out var error) && error.Length == 0 &&
                       snapshot.Policy == DetailedMapRuntimePolicy.DetailedMap && snapshot.Catalog != null,
                    $"Bundled offline catalog for {key} must acquire cleanly.");
                byte validFloor = key == DetailedMapScenarioCatalog.PilgrimsTraverse21To30.Key ? (byte)21 : (byte)31;
                uint validTerritory = snapshot.Catalog!.TerritoryId;
                Assert(DetailedMapUsagePolicy.Applies(snapshot.Catalog, 4, validTerritory, validFloor),
                    $"Catalog {key} must apply to matching PT territory/floor.");
                Assert(!DetailedMapUsagePolicy.Applies(snapshot.Catalog, 3, validTerritory, validFloor) &&
                       !DetailedMapUsagePolicy.Applies(snapshot.Catalog, 4, validTerritory + 1, validFloor) &&
                       !DetailedMapUsagePolicy.Applies(snapshot.Catalog, 4, validTerritory, 99),
                    $"Catalog {key} must reject wrong dungeon, territory, or floor.");
                manager.ReleaseRunSnapshot();
            }

            Assert(manager.TryAcquireRunSnapshot(true, "eo-21-30", out var fallback, out _) &&
                fallback.Policy == DetailedMapRuntimePolicy.PalantirOnly && fallback.Catalog == null &&
                fallback.ScenarioKey == "eo-21-30", "Missing EO maps must not reuse the previous PT catalog.");
            manager.ReleaseRunSnapshot();

            Assert(DetailedMapCatalogManager.PreferBundled("2026-12-09.2", "2026-12-09.1", true) &&
                   !DetailedMapCatalogManager.PreferBundled("2026-12-09.1", "2026-12-09.2", true) &&
                   DetailedMapCatalogManager.PreferBundled("2026-12-09.1", "2026-12-09.1", false),
                "PreferBundled must pick newer releases or replace incomplete identical releases.");
        }
        finally
        {
            if (Directory.Exists(configRoot)) Directory.Delete(configRoot, recursive: true);
        }
    }

    private static void TestAetherpoolExchangeAndRelicPolicies()
    {
        foreach (var (id, start, npc, item) in new (uint, int, uint, uint)[]
        {
            (1, 51, 1017338, 23165),
            (2, 21, 1025848, 23166),
            (3, 21, 1044503, 38943),
            (4, 21, 1054944, 47098)
        })
        {
            var dungeon = AetherpoolExchangePolicy.GetDungeon(id);
            Assert(dungeon != null && dungeon.StartFloor == start && dungeon.NpcId == npc && dungeon.ItemId == item,
                $"Unexpected grip exchange configuration for dungeon {id}.");
            Assert(RelicFarmingPolicy.TryCreate(id, SaveUse.Create, start, 1, false,
                    new FarmingTargets(false, true, true, false), out var plan, out var err) && err == "" && plan != null,
                $"Relic farming plan must be valid for dungeon {id}.");
        }

        Assert(AetherpoolExchangePolicy.IsCraftConfirmation("制作正统聚魔柄") &&
               AetherpoolExchangePolicy.IsCraftConfirmation("Synthesize an Orthos aetherpool grip.") &&
               AetherpoolExchangePolicy.IsCraftConfirmation("「オルト魔器柄」の作成") &&
               !AetherpoolExchangePolicy.IsCraftConfirmation("将聚魔柄带出迷宫"),
            "Grip craft prompt matching must accept CHS/TC/EN/JA (including EO Synthesize) and reject forbidden prompts.");

        Assert(AetherpoolExchangePolicy.ComputePlannedExchanges(55, 62, new(50, 4), 14) == 4 &&
               AetherpoolExchangePolicy.ComputePlannedExchanges(49, 99, new(50, 4), 14) == 0 &&
               AetherpoolExchangePolicy.ComputePlannedExchanges(50, 50, new(50, 4), 14) == 3,
            "Planned grip exchanges must respect minimum of weapon/armor, threshold, reserve, and batch cap.");

        var store = new AetherpoolStateStore();
        var now = DateTime.UtcNow;
        store.Observe(42, 3, 55, 60, AetherpoolSource.InDutyMemory, now);
        Assert(store.TryGet(42, 3, now, out var r) && r.Weapon == 55 && r.Armor == 60,
            "AetherpoolStateStore must track EO (dungeon 3) readings.");
        Assert(store.RecordConfirmedCraft(42, 3, now.AddSeconds(1)) &&
               store.TryGet(42, 3, now.AddSeconds(2), out var after) && after.Weapon == 45 && after.Armor == 50,
            "Confirmed craft must deduct 10 from both weapon and armor.");

        var receipt = new GripCraftReceipt();
        receipt.Begin(10, now);
        Assert(receipt.ConfirmOnce() && receipt.Observe(11, now.AddSeconds(1), out bool normalDone, out var normalErr) &&
               normalDone && normalErr == "" && !receipt.Pending && !receipt.ConfirmationSent,
            "Standard grip craft confirmation must complete on +1 inventory delta.");

        receipt.Begin(11, now);
        Assert(receipt.Observe(12, now.AddMilliseconds(250), out bool autoDone, out var autoErr) &&
               autoDone && autoErr == "" && !receipt.Pending,
            "A +1 inventory delta while pending must succeed even when YesAlready/TextAdvance confirmed SelectYesno first.");

        receipt.Begin(12, now);
        Assert(!receipt.Observe(14, now.AddSeconds(1), out _, out var jumpErr) && jumpErr.Length > 0,
            "An unexpected +2 inventory jump must still be rejected.");

        var decReceipt = new GripCraftReceipt();
        decReceipt.Begin(12, now);
        Assert(!decReceipt.Observe(11, now.AddSeconds(1), out _, out var decErr) && decErr.Length > 0,
            "A negative inventory delta during craft must still be rejected.");

        var frailtyReserve = new HohRelicFrailtyReserve();
        Assert(!frailtyReserve.Observe(21, 1) && !frailtyReserve.Observe(21, 2) &&
               frailtyReserve.Observe(22, 2) && !frailtyReserve.Observe(22, 1),
            "HoH relic frailty reserve must save 1 for the F30 boss and spend the 2nd on the next floor.");

        Assert(RelicFarmingPolicy.TryCreate(2, SaveUse.Create, 21, 1, false,
                new FarmingTargets(false, true, true, false), out var hohRelic, out _) && hohRelic != null &&
               HohRelicMagicitePolicy.ShouldSpendAtBoss(hohRelic, new(2, 30, true, true, true, false, 2)) &&
               !HohRelicMagicitePolicy.ShouldSpendAtBoss(hohRelic, new(2, 29, false, true, true, false, 2)),
            "HoH relic magicite boss spending must only trigger on F30 boss in combat.");
    }

    private static void TestFailureRecoveryAndExitPolicies()
    {
        Assert(FailedAttemptRecoveryPolicy.ShouldObserveFailure(new(true, true, false, true, true, false, false)) &&
               !FailedAttemptRecoveryPolicy.ShouldObserveFailure(new(true, true, false, false, true, false, false)),
            "Failure result fallback must require dead player and recognized native result.");

        string fp = new string('A', 64);
        var enterableSave = new SaveSlotSnapshot(0, false, 21, "21", "char", Enterable: true) { RowFingerprint = fp };
        var emptySlot = new SaveSlotSnapshot(1, true, 0, "空");
        Assert(FailedAttemptRecoveryPolicy.TryResolve([enterableSave, emptySlot], 0, 21, null, out var resolved, out _) &&
               resolved == enterableSave,
            "Failure save reconciliation must verify the owned slot.");

        Assert(FarmingPlan.TryCreate(FarmingMode.NormalSummit, SaveUse.Create, 21, 1, false, false, true, true, false,
                out var eoPlan, out _, dungeonId: 3) && eoPlan != null,
            "EO floor 21 normal summit plan must succeed.");
        var retryDecision = new FarmingSessionDecision(false, 21, true, true, "");
        var preserved = FailedAttemptRecoveryPolicy.Reconcile(eoPlan! with { ContinueOnFailure = true }, retryDecision, enterableSave);
        Assert(!preserved.DeleteOwnedSave && preserved.RecoverFailure && preserved.NextFloor == 21,
            "An enterable failed save must be resumed without deletion.");
        var wiped = FailedAttemptRecoveryPolicy.Reconcile(eoPlan! with { ContinueOnFailure = true }, retryDecision, enterableSave with { Enterable = false, FailedRun = true });
        Assert(wiped.DeleteOwnedSave && wiped.RecoverFailure,
            "An unenterable failed save must still be deleted before restart.");

        Assert(ExitUiPolicy.Decide(new ExitFacts(false, false, true, false, false, ExitUiKind.Result) { ResultWindowPresent = true }, true) == ExitAction.LeaveResult,
            "A lingering DeepDungeonResult window must be closed before completing exit.");
        Assert(TerminalRewardExitPolicy.TryGetExitBaseId(1, 200, out _) &&
               TerminalRewardExitPolicy.TryGetExitBaseId(2, 100, out _) &&
               TerminalRewardExitPolicy.TryGetExitBaseId(3, 100, out _) &&
               TerminalRewardExitPolicy.TryGetExitBaseId(4, 100, out _),
            "TerminalRewardExitPolicy must recognize all four deep dungeon terminal floors including EO 100.");
    }

    private static void TestFreeExplorationExternalAndDualSave()
    {
        foreach (uint dungeon in new uint[] { 1, 2, 3, 4 })
        {
            int start = FreeExplorationPolicy.NewSaveStarts(dungeon).Last();
            int end = start + 19;
            Assert(FreeExplorationPolicy.TryCreate(dungeon, start, end, 2, false,
                    new FarmingTargets(true, true, true, true), true, false, out var plan, out var err) &&
                   err == "" && plan != null,
                $"Free exploration must support dungeon {dungeon} ({start}-{end}).");

            var dualPlan = TaskContinuationPolicy.WithRetention(plan!, keep: true);
            Assert(TaskContinuationPolicy.Dual(dualPlan) && TaskContinuationPolicy.PreserveSave(dualPlan) &&
                   !TaskContinuationPolicy.CanDeleteSave(dualPlan),
                $"Dual-save mode must preserve saves for dungeon {dungeon}.");

            string fp = new string('B', 64);
            var existing = new SaveSlotSnapshot(0, false, start, $"{start}", "hero", Enterable: true) { RowFingerprint = fp };
            var empty = new SaveSlotSnapshot(1, true, 0, "空", Enterable: true);
            Assert(ExternalSavePolicy.TryValidate(existing, [existing, empty], dungeon, out var extErr) && extErr == "",
                $"External save validation must succeed for dungeon {dungeon}.");

            Assert(SecondSavePolicy.Decide(dualPlan, empty, out int nextStart) == SecondSaveAction.Create && nextStart == start,
                "Empty second slot must create a new save.");
            var wiped = existing with { Index = 1, Enterable = false, FailedRun = true };
            Assert(SecondSavePolicy.Decide(dualPlan, wiped, out _) == SecondSaveAction.Rebuild,
                "Wiped unenterable second slot must trigger rebuild.");
            var completed = existing with { Index = 1, StartFloor = end + 1, CompletedRun = true, Enterable = false };
            Assert(SecondSavePolicy.Decide(dualPlan, completed, out _) == SecondSaveAction.Complete,
                "Already completed second slot must complete immediately.");
        }
    }

    private static void TestEurekaOrthosTravelAndJobPolicy()
    {
        var eo = DungeonCatalog.EurekaOrthos;
        Assert(eo.AetheryteId == 24 && eo.TerritoryIdOutside == 156 &&
               eo.RelayNpcDataId == 1044509 && eo.NpcDataId == 1044504 &&
               eo.DirectWalkInEntranceZone && eo.EntranceZoneRadius > 0f,
            "Eureka Orthos catalog must define Mor Dhona aetheryte 24, relay NPC 1044509, entrance NPC 1044504, and direct entrance walk.");
        Assert(Vector3.Distance(eo.RelayPosition, new Vector3(17.6f, 20.6f, -664.8f)) < 0.01f &&
               Vector3.Distance(eo.EntrancePosition, new Vector3(669.2f, -1.2f, -112.3f)) < 0.01f,
            "Eureka Orthos relay and entrance coordinates must match verified world positions.");
        Assert(EurekaOrthosTravelPolicy.IsWithinStrictNpcDistance(0.68f) &&
               EurekaOrthosTravelPolicy.IsWithinStrictNpcDistance(0.88f) &&
               !EurekaOrthosTravelPolicy.IsWithinStrictNpcDistance(1.0f) &&
               !EurekaOrthosTravelPolicy.IsWithinStrictNpcDistance(1.2f),
            "Both Eureka Orthos NPC approach positions must strictly enforce distance < 1.0m.");

        Assert(EurekaOrthosTravelPolicy.IsInEntranceZone(true, 6f, 50f) &&
               !EurekaOrthosTravelPolicy.IsInEntranceZone(true, 850f, 50f),
            "Entrance zone detection must separate Hall of the Eight Sentinels from Revenant's Toll.");
        Assert(EurekaOrthosTravelPolicy.NeedsZoneTeleport(129, 156, true, false, 999f) &&
               EurekaOrthosTravelPolicy.NeedsZoneTeleport(156, 156, true, false, 200f) &&
               !EurekaOrthosTravelPolicy.NeedsZoneTeleport(156, 156, true, false, 14f) &&
               !EurekaOrthosTravelPolicy.NeedsZoneTeleport(156, 156, true, true, 854f),
            "Zone teleport check must teleport from other zones or far Mor Dhona, but not from Revenant's Toll or Hall of the Eight Sentinels.");
        Assert(EurekaOrthosTravelPolicy.SelectRelayDialogAction(selectYesnoReady: true, talkReady: true) == RelayDialogAction.ConfirmYes &&
               EurekaOrthosTravelPolicy.SelectRelayDialogAction(selectYesnoReady: false, talkReady: true) == RelayDialogAction.AdvanceTalk &&
               EurekaOrthosTravelPolicy.SelectRelayDialogAction(selectYesnoReady: false, talkReady: false) == RelayDialogAction.None,
            "Relay dialog must prioritize SelectYesno confirmation over underlying Talk.");
        Assert(!EurekaOrthosTravelPolicy.ShouldMount(canMount: true, directWalkOnly: true, isRelayLeg: false, teleportRequested: true, 6f, 5.5f) &&
               !EurekaOrthosTravelPolicy.ShouldMount(canMount: true, directWalkOnly: false, isRelayLeg: true, teleportRequested: true, 14f, 5.5f) &&
               EurekaOrthosTravelPolicy.ShouldMount(canMount: true, directWalkOnly: false, isRelayLeg: true, teleportRequested: true, 40f, 5.5f) &&
               !EurekaOrthosTravelPolicy.ShouldMount(canMount: false, directWalkOnly: false, isRelayLeg: false, teleportRequested: true, 100f, 5.5f),
            "Mount policy must never stall in no-mount or direct-walk zones, and should walk short relay distances.");

        Assert(RecommendedJobPolicy.IsRecommended(3, RecommendedJobPolicy.BlackMageJobId) &&
               !RecommendedJobPolicy.IsRecommended(3, PotdMachinistActionPolicy.MachinistJobId) &&
               RecommendedJobPolicy.TryGetWarning(3, 31, out var eoWarn) && eoWarn.Contains("黑魔法師"),
            "Eureka Orthos must recommend Black Mage only.");
        Assert(RecommendedJobPolicy.IsRecommended(4, RecommendedJobPolicy.BlackMageJobId) &&
               RecommendedJobPolicy.IsRecommended(4, PotdMachinistActionPolicy.MachinistJobId) &&
               RecommendedJobPolicy.TryGetWarning(4, 39, out var ptWarn) && ptWarn.Contains("黑魔法師或機工士"),
            "Pilgrim's Traverse must continue recommending Black Mage or Machinist.");
        Assert(RecommendedJobPolicy.IsRecommended(1, 31) && RecommendedJobPolicy.IsRecommended(2, 31),
            "PotD and HoH must not emit soft recommendation popups.");
    }

    private static void TestHoardHazardAvoidancePriority()
    {
        foreach (var kind in new[]
        {
            FloorObjectiveKind.DiscoverHoard,
            FloorObjectiveKind.CompleteKnownHoard,
            FloorObjectiveKind.OpenVisibleBandedChest,
            FloorObjectiveKind.OpenPlannedChest
        })
        {
            Assert(HoardHazardPriorityPolicy.ShouldPreemptObjective(planForHazards: true, playerDead: false, kind),
                $"Active hazards must preempt {kind} so damage avoidance takes priority.");
            Assert(HoardHazardPriorityPolicy.ShouldFreezeWorkSwitch(planForHazards: true, playerDead: false, kind),
                $"Active hazards must freeze route head switching during {kind} avoidance.");
            Assert(!HoardHazardPriorityPolicy.ShouldPreemptObjective(planForHazards: false, playerDead: false, kind) &&
                   !HoardHazardPriorityPolicy.ShouldPreemptObjective(planForHazards: true, playerDead: true, kind),
                $"No preemption for {kind} when hazards are absent or player is dead.");
        }

        foreach (var kind in new[]
        {
            FloorObjectiveKind.None,
            FloorObjectiveKind.FinishCombatBeforePassage,
            FloorObjectiveKind.DefeatBoss,
            FloorObjectiveKind.EnterPassage,
            FloorObjectiveKind.FindPassage
        })
        {
            Assert(!HoardHazardPriorityPolicy.ShouldPreemptObjective(planForHazards: true, playerDead: false, kind),
                $"Hazard preemption policy must not override {kind}.");
        }

        Assert(HoardHazardPriorityPolicy.HazardAvoidancePriority < 10,
            "Hazard avoidance priority must strictly outrank normal floor objective priority (10).");
    }

    private static void TestEvidenceInstanceContextProjection()
    {
        var bundle = new FloorEvidenceBundle
        {
            CollectorVersion = "3.0.1+test",
            FloorInstanceId = "0123456789abcdef0123456789abcdef",
            DungeonId = 3,
            Floor = 21,
            FloorSetStart = 21,
            TerritoryId = 1101,
            ActiveLayoutIndex = 1,
            AcquisitionMode = FloorEvidenceAcquisitionMode.NaturalGameplay,
            RoomBindings =
            [
                new FloorRoomBinding { RoomIndex = 7, ConnectionFlags = 15, RoomCenter = new RawWorldPosition(10f, 0f, 10f) },
                new FloorRoomBinding { RoomIndex = 12, ConnectionFlags = 7, RoomCenter = new RawWorldPosition(20f, 0f, 20f) }
            ],
            ExactHoardObservations =
            [
                new ExactHoardPositionObservation
                {
                    RawWorldPosition = new RawWorldPosition(21f, 0f, 21f),
                    RoomIndex = 12,
                    Source = ExactHoardObservationSource.Banded
                }
            ],
            InstanceContext = new FloorInstanceContextObservation
            {
                RunId = "abcdef123456",
                DirectorStartTimestamp = 1797686700,
                DirectorEndTimestamp = 1797690300,
                FloorEnterServerTime = 1797686712,
                FloorEnterUtcMs = 1797686712345,
                PreEntryUtcMs = 1797686698120,
                PreEntryServerTime = 1797686698,
                EntrySaveSlot = 0,
                SpawnRoomIndex = 7,
                PassageRoomIndex = 12,
                HoardCountAtEntry = 0,
                SafetyActive = false,
                LayoutInitializationType = 2,
                WeaponLevel = 99,
                ArmorLevel = 99,
                StatusId = 0,
                BanId = 0,
                DangerId = 0,
                MinObjectEntityId = 0x40001a20u
            }
        };

        Assert(DetailedMapEvidenceProjector.TryProject(bundle, null, out var projected, out var error) && projected != null,
            $"EO 21-30 evidence with InstanceContext must project cleanly without a catalog release (error={error}).");
        Assert(projected!.ScenarioKey == DetailedMapScenarioCatalog.EurekaOrthos21To30.Key,
            "Projected scenario key must be eo-21-30.");
        Assert(projected.Terminal.Reason.Contains("|m1:r=abcdef123456,dst=1797686700,det=1797690300,fst=1797686712,", StringComparison.Ordinal) &&
               projected.Terminal.Reason.Contains(",sp=7,pg=12,hc=0,saf=0,lt=2,sl=0,wl=99,al=99,ef=0.0.0,e0=40001a20", StringComparison.Ordinal),
            $"Projected Terminal.Reason must preserve compact instance context metadata (got: {projected.Terminal.Reason}).");

        // Verify strict wire round-trip (identical to live NewFolderThreeMapServer ingestion)
        var batch = DetailedMapEvidenceContract.CreateCanonicalBatch([projected]);
        byte[] wire = DetailedMapEvidenceContract.SerializeCanonical(batch);
        var reparsed = DetailedMapEvidenceContract.Parse(wire);
        Assert(reparsed.Floors.Length == 1 && reparsed.Floors[0].Terminal.Reason == projected.Terminal.Reason,
            "Strict canonical wire round-trip must succeed cleanly.");
    }

    private static void TestDeepDungeonMachinistRotation()
    {
        static MachinistSkillState Ready(float charges = 1f, float maxCharges = 1f) =>
            new(Unlocked: true, ReadyForUse: true, CooldownRemaining: 0f, CooldownToFull: 0f, Charges: charges, MaxCharges: maxCharges);
        static MachinistSkillState Cooling(float cd, float maxCharges = 1f) =>
            new(Unlocked: true, ReadyForUse: false, CooldownRemaining: cd, CooldownToFull: cd, Charges: 0f, MaxCharges: maxCharges);

        static MachinistRotationInput BaseInput(
            SmartAoeEvaluation smartAoe,
            byte level = 60,
            bool abilitiesProhibited = false,
            bool weaponskillsProhibited = false,
            bool isBoss = true,
            bool canWeave = true,
            bool canGcd = true) => new(
                PlayerLevel: level,
                InCombat: true,
                IsBossTarget: isBoss,
                IsPreBossFloor: false,
                PassageOpen: false,
                IsDeepDungeonHaste: false,
                PlayerCurrentHp: 10000,
                PlayerMaxHp: 10000,
                TargetCurrentHp: 50000,
                TargetMaxHp: 50000,
                TargetCastInterruptible: false,
                TargetHasDismantle: false,
                PlayerHasRangedMitigation: false,
                AbilitiesProhibited: abilitiesProhibited,
                WeaponskillsProhibited: weaponskillsProhibited,
                PlayerIncapacitated: false,
                TargetInvulnerable: false,
                ActionsBlocked: false,
                CanWeaveOgcd: canWeave,
                CanUseGcd: canGcd,
                GcdRemaining: canWeave ? 1.5f : 0.1f,
                GcdTotal: 2.5f,
                ComboAction: 0,
                ComboRemaining: 0f,
                Heat: 50,
                Battery: 50,
                IsOverheated: false,
                OverheatRemaining: 0f,
                IsRobotActive: false,
                HasReassembled: false,
                HyperchargedRemaining: 0f,
                ExcavatorReadyRemaining: 0f,
                FullMetalMachinistRemaining: 0f,
                HasWildfireActive: false,
                RecentlyUsedHypercharge: false,
                RecentlyUsedReassemble: false,
                RecentlyUsedWildfire: false,
                RecentlyUsedBioblaster: false,
                RecentlyUsedMitigation: false,
                SmartAoe: smartAoe,
                HotShotOrAirAnchor: Cooling(20f),
                Drill: Cooling(15f),
                Bioblaster: default,
                ChainSaw: default,
                Excavator: default,
                FullMetalField: default,
                SpreadShotOrScattergun: Ready(),
                HeatBlastOrBlazingShot: Ready(),
                AutoCrossbow: Ready(),
                Reassemble: Ready(),
                GaussOrDoubleCheck: Ready(1.2f, 2f),
                RicochetOrCheckmate: Ready(1.8f, 2f),
                Hypercharge: Ready(),
                Wildfire: Ready(),
                QueenOrRook: Ready(),
                BarrelStabilizer: default,
                HeadGraze: Ready(),
                SecondWind: Ready(),
                Tactician: Ready(),
                Dismantle: default);

        // 1. Smart AoE geometry: isolated target allows Circle, Line, Cone.
        var playerPos = new Vector3(0f, 0f, 0f);
        var targetPos = new Vector3(0f, 0f, 10f);
        var isolated = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartAlways, playerPos, targetPos, 0.5f, 2.0f,
            [new SmartAoeEnemy(1, targetPos, 0.5f, true, true)]);
        Assert(isolated.CircleAllowed && isolated.LineAllowed && isolated.ConeAllowed && isolated.EngagedInCone == 1,
            "Isolated target must allow Circle, Line, and Cone AoE.");

        // 1b. Restricted-floor gating: SmartOnRestrictedFloors allows free AoE on safe/boss floors and activates Smart AoE on PoTD 141-199 & HoH 91-99.
        Assert(DeepDungeonSmartAoePolicy.ResolveEffectiveMode(SmartAoeMode.SmartOnRestrictedFloors, 1, 50) == SmartAoeMode.AlwaysAllow,
            "PoTD F50 must use free AoE under SmartOnRestrictedFloors.");
        Assert(DeepDungeonSmartAoePolicy.ResolveEffectiveMode(SmartAoeMode.SmartOnRestrictedFloors, 1, 140) == SmartAoeMode.AlwaysAllow,
            "PoTD F140 boss floor must use free AoE under SmartOnRestrictedFloors.");
        Assert(DeepDungeonSmartAoePolicy.ResolveEffectiveMode(SmartAoeMode.SmartOnRestrictedFloors, 1, 141) == SmartAoeMode.SmartAlways,
            "PoTD F141 must enable Smart AoE under SmartOnRestrictedFloors.");
        Assert(DeepDungeonSmartAoePolicy.ResolveEffectiveMode(SmartAoeMode.SmartOnRestrictedFloors, 1, 150) == SmartAoeMode.AlwaysAllow,
            "PoTD F150 boss floor must use free AoE under SmartOnRestrictedFloors.");
        Assert(DeepDungeonSmartAoePolicy.ResolveEffectiveMode(SmartAoeMode.SmartOnRestrictedFloors, 2, 90) == SmartAoeMode.AlwaysAllow,
            "HoH F90 must use free AoE under SmartOnRestrictedFloors.");
        Assert(DeepDungeonSmartAoePolicy.ResolveEffectiveMode(SmartAoeMode.SmartOnRestrictedFloors, 2, 91) == SmartAoeMode.SmartAlways,
            "HoH F91 must enable Smart AoE under SmartOnRestrictedFloors.");

        // 2. Unengaged mob 6.0m from target (inside 5m + 0.5 hitbox + 2.0 buffer = 7.5m) blocks Circle AoE.
        var nearCircle = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartAlways, playerPos, targetPos, 0.5f, 2.0f,
            [
                new SmartAoeEnemy(1, targetPos, 0.5f, true, true),
                new SmartAoeEnemy(2, new Vector3(6.0f, 0f, 10f), 0.5f, false, false),
            ]);
        Assert(!nearCircle.CircleAllowed && nearCircle.UnengagedInCircle == 1 && nearCircle.LineAllowed,
            "Unengaged mob near target must block Circle AoE while keeping Line AoE clear.");
        var nearCircleOnLowFloor = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartOnRestrictedFloors, playerPos, targetPos, 0.5f, 2.0f,
            [
                new SmartAoeEnemy(1, targetPos, 0.5f, true, true),
                new SmartAoeEnemy(2, new Vector3(6.0f, 0f, 10f), 0.5f, false, false),
            ],
            dungeonId: 1, floor: 50);
        Assert(nearCircleOnLowFloor.CircleAllowed && nearCircleOnLowFloor.LineAllowed,
            "SmartOnRestrictedFloors must allow Circle/Line AoE freely on non-restricted PoTD F50.");
        var nearCircleOnHighFloor = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartOnRestrictedFloors, playerPos, targetPos, 0.5f, 2.0f,
            [
                new SmartAoeEnemy(1, targetPos, 0.5f, true, true),
                new SmartAoeEnemy(2, new Vector3(6.0f, 0f, 10f), 0.5f, false, false),
            ],
            dungeonId: 1, floor: 141);
        Assert(!nearCircleOnHighFloor.CircleAllowed,
            "SmartOnRestrictedFloors must block Circle AoE near unengaged mob on PoTD F141.");

        // 3. Unengaged mob behind target in 25m x 4m line corridor blocks Line AoE (Chain Saw).
        var behindInLine = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartAlways, playerPos, targetPos, 0.5f, 2.0f,
            [
                new SmartAoeEnemy(1, targetPos, 0.5f, true, true),
                new SmartAoeEnemy(3, new Vector3(1.5f, 0f, 22f), 0.5f, false, false),
            ]);
        Assert(behindInLine.CircleAllowed && !behindInLine.LineAllowed && behindInLine.UnengagedInLine == 1,
            "Unengaged mob in 25m corridor must block Line AoE while keeping Circle AoE clear.");

        // 4. Cone AoE: 3 engaged mobs safe -> allowed; adding 1 unengaged mob inside 12m cone -> blocked.
        var threeEngaged = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartAlways, playerPos, targetPos, 0.5f, 2.0f,
            [
                new SmartAoeEnemy(1, targetPos, 0.5f, true, true),
                new SmartAoeEnemy(2, new Vector3(-2f, 0f, 9f), 0.5f, true, false),
                new SmartAoeEnemy(3, new Vector3(2f, 0f, 9f), 0.5f, true, false),
            ]);
        Assert(threeEngaged.ConeAllowed && threeEngaged.EngagedInCone == 3,
            "Three engaged mobs in cone with zero unengaged mobs must allow Cone AoE.");
        var threeEngagedPlusUnpulled = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SmartAlways, playerPos, targetPos, 0.5f, 2.0f,
            [
                new SmartAoeEnemy(1, targetPos, 0.5f, true, true),
                new SmartAoeEnemy(2, new Vector3(-2f, 0f, 9f), 0.5f, true, false),
                new SmartAoeEnemy(3, new Vector3(2f, 0f, 9f), 0.5f, true, false),
                new SmartAoeEnemy(4, new Vector3(5f, 0f, 10f), 0.5f, false, false),
            ]);
        Assert(!threeEngagedPlusUnpulled.ConeAllowed && threeEngagedPlusUnpulled.UnengagedInCone == 1,
            "Any unengaged mob inside extended cone must block Cone AoE.");

        // 5. SingleTargetOnly / blocked Circle MUST STILL use Wildfire, Hypercharge, Reassemble, Drill!
        var stOnly = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.SingleTargetOnly, playerPos, targetPos, 0.5f, 2.0f,
            [new SmartAoeEnemy(1, targetPos, 0.5f, true, true)]);
        var wfDecision = DeepDungeonMachinistPolicy.Decide(BaseInput(stOnly));
        Assert(wfDecision.ActionId == MchActionIds.Wildfire,
            $"SingleTargetOnly must still cast Wildfire (got {wfDecision.ActionId}).");

        var hcDecision = DeepDungeonMachinistPolicy.Decide(BaseInput(stOnly) with { Wildfire = Cooling(60f) });
        Assert(hcDecision.ActionId == MchActionIds.Hypercharge,
            $"SingleTargetOnly must still cast Hypercharge (got {hcDecision.ActionId}).");

        var reassembleBeforeDrill = DeepDungeonMachinistPolicy.Decide(BaseInput(stOnly) with
        {
            Drill = Ready(),
            Wildfire = Cooling(60f),
            Hypercharge = Cooling(10f),
            Heat = 20,
            Battery = 20
        });
        Assert(reassembleBeforeDrill.ActionId == MchActionIds.Reassemble,
            $"SingleTargetOnly must still cast Reassemble before Drill (got {reassembleBeforeDrill.ActionId}).");

        var drillDecision = DeepDungeonMachinistPolicy.Decide(BaseInput(stOnly, canWeave: false) with
        {
            Drill = Ready(),
            HasReassembled = true
        });
        Assert(drillDecision.ActionId == MchActionIds.Drill,
            $"SingleTargetOnly must still cast Drill (got {drillDecision.ActionId}).");

        // 6. Smart Circle blocked: Ricochet skipped, GaussRound (Lv60 single target) fires; at Lv92 DoubleCheck also skipped!
        var ogcdOnlyInput = BaseInput(nearCircle, level: 60, canWeave: true, canGcd: false) with
        {
            Wildfire = Cooling(60f),
            Hypercharge = Cooling(10f),
            Reassemble = Cooling(30f),
            QueenOrRook = Cooling(10f),
            Heat = 20,
            Battery = 20
        };
        var lv60Gauss = DeepDungeonMachinistPolicy.Decide(ogcdOnlyInput);
        Assert(lv60Gauss.ActionId == MchActionIds.GaussRound,
            $"When Circle AoE is blocked at Lv60, must skip Ricochet and fire single-target GaussRound (got {lv60Gauss.ActionId}).");

        var lv92Blocked = DeepDungeonMachinistPolicy.Decide(ogcdOnlyInput with { PlayerLevel = 92 });
        Assert(lv92Blocked.ActionId == 0,
            $"When Circle AoE is blocked at Lv92+, DoubleCheck and Checkmate must both be suppressed (got {lv92Blocked.ActionId}).");

        var lv60RicochetSafe = DeepDungeonMachinistPolicy.Decide(ogcdOnlyInput with { SmartAoe = isolated });
        Assert(lv60RicochetSafe.ActionId == MchActionIds.Ricochet,
            $"When Circle AoE is safe and Ricochet has higher charges, must fire Ricochet (got {lv60RicochetSafe.ActionId}).");

        // 7. Ability Prohibition (Status 1092/5): NEVER emits any oGCD, cleanly emits GCD instead!
        var banInput = BaseInput(isolated, abilitiesProhibited: true, canWeave: true, canGcd: false) with
        {
            TargetCastInterruptible = true,
            PlayerCurrentHp = 2000
        };
        var banOgcd = DeepDungeonMachinistPolicy.Decide(banInput);
        Assert(banOgcd.ActionId == 0,
            $"Ability Prohibition must suppress ALL oGCDs (got {banOgcd.ActionId}).");

        var banGcd = DeepDungeonMachinistPolicy.Decide(banInput with { CanUseGcd = true, Drill = Ready() });
        Assert(banGcd.ActionId == MchActionIds.Drill && !banGcd.IsOgcd,
            $"Ability Prohibition must still cast Drill GCD cleanly (got {banGcd.ActionId}).");

        // 8. Interrupt priority & Overheat HeatBlast & Combo expiry save
        var interruptDecision = DeepDungeonMachinistPolicy.Decide(BaseInput(isolated) with { TargetCastInterruptible = true });
        Assert(interruptDecision.ActionId == MchActionIds.HeadGraze,
            $"Interruptible target cast must trigger Head Graze immediately (got {interruptDecision.ActionId}).");

        var overheatDecision = DeepDungeonMachinistPolicy.Decide(BaseInput(isolated, canWeave: false) with
        {
            IsOverheated = true,
            OverheatRemaining = 6.0f
        });
        Assert(overheatDecision.ActionId == MchActionIds.HeatBlast,
            $"Overheated single target must cast Heat Blast (got {overheatDecision.ActionId}).");

        var comboSave = DeepDungeonMachinistPolicy.Decide(BaseInput(isolated, canWeave: false) with
        {
            ComboAction = MchActionIds.SlugShot,
            ComboRemaining = 3.5f,
            Drill = Ready()
        });
        Assert(comboSave.ActionId == MchActionIds.CleanShot,
            $"Expiring SlugShot combo must finish CleanShot before Drill (got {comboSave.ActionId}).");

        // 9. Solo Deep Dungeon normal mob with food-boosted PlayerMaxHp (e.g., PoTD F39 mob 4148 HP vs player 6012 MaxHp):
        //    Wildfire, Hypercharge, and Rook/Queen must ALL fire cleanly instead of stalling!
        var ddMobInput = BaseInput(isolated, level: 52, isBoss: false) with
        {
            PlayerCurrentHp = 6012,
            PlayerMaxHp = 6012,
            TargetCurrentHp = 4148,
            TargetMaxHp = 4148,
            Heat = 65,
            Battery = 50
        };
        Assert(DeepDungeonMachinistPolicy.Decide(ddMobInput).ActionId == MchActionIds.Wildfire,
            "Healthy solo DD normal mob (4148 HP vs 6012 PlayerMaxHp) must trigger Wildfire.");
        Assert(DeepDungeonMachinistPolicy.Decide(ddMobInput with { Wildfire = Cooling(60f) }).ActionId == MchActionIds.Hypercharge,
            "Healthy solo DD normal mob must trigger Hypercharge at 65 Heat.");
        Assert(DeepDungeonMachinistPolicy.Decide(ddMobInput with { Wildfire = Cooling(60f), Hypercharge = Cooling(10f), Heat = 20, Reassemble = Cooling(30f) }).ActionId == MchActionIds.RookAutoturret,
            "Healthy solo DD normal mob must summon Rook/Queen at 50 Battery.");
        Assert(DeepDungeonMachinistPolicy.Decide(ddMobInput with { HasWildfireActive = true }).ActionId != MchActionIds.Wildfire,
            "Must never re-cast Wildfire while Wildfire is already active (prevents Detonator misfire).");

        // 10. Pre-boss floor (F9/19/.../189): hold Wildfire, Barrel Stabilizer, and Queen/Rook when passage is open
        //     or target is <= 65% HP so we enter the Boss floor with full burst ready.
        var preBossOpen = ddMobInput with { IsPreBossFloor = true, PassageOpen = true };
        var preBossDecision = DeepDungeonMachinistPolicy.Decide(preBossOpen);
        Assert(preBossDecision.ActionId != MchActionIds.Wildfire &&
               preBossDecision.ActionId != MchActionIds.BarrelStabilizer &&
               preBossDecision.ActionId != MchActionIds.RookAutoturret,
            $"Pre-boss floor with passage open must hold long burst CDs (got {preBossDecision.ActionId}).");

        // 11. Y-axis position offset active: disable player-originated Cone AoEs (Spread Shot/Scattergun, Auto Crossbow,
        //     Bioblaster) even with 3+ engaged mobs & AlwaysAllow mode, falling back to single-target GCDs & Heat Blast,
        //     while keeping target-centered Circle AoEs (Ricochet) allowed when safe.
        SmartAoeEnemy[] offsetConeEnemies =
        [
            new(1, new Vector3(0, 0, 5), 0.5f, InCombat: true, IsPrimaryTarget: true),
            new(2, new Vector3(1, 0, 5), 0.5f, InCombat: true, IsPrimaryTarget: false),
            new(3, new Vector3(-1, 0, 5), 0.5f, InCombat: true, IsPrimaryTarget: false),
        ];
        var coneNoOffset = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.AlwaysAllow, Vector3.Zero, new Vector3(0, 0, 5), 0.5f, 2.0f, offsetConeEnemies, yAxisOffsetActive: false);
        Assert(coneNoOffset.ConeAllowed && coneNoOffset.EngagedInCone == 3,
            "Without Y-axis offset, 3 engaged mobs in cone must allow cone AoEs.");

        var coneWithOffset = DeepDungeonSmartAoePolicy.Evaluate(
            SmartAoeMode.AlwaysAllow, Vector3.Zero, new Vector3(0, 0, 5), 0.5f, 2.0f, offsetConeEnemies, yAxisOffsetActive: true);
        Assert(!coneWithOffset.ConeAllowed && coneWithOffset.CircleAllowed && coneWithOffset.EngagedInCone == 3,
            "When Y-axis offset is active, ConeAllowed must be false while CircleAllowed remains true.");

        var aoeFallbackFiller = DeepDungeonMachinistPolicy.Decide(BaseInput(coneWithOffset, level: 60, canWeave: false) with
        {
            Drill = Cooling(15f),
            HotShotOrAirAnchor = Cooling(20f),
            SpreadShotOrScattergun = Ready(),
            Bioblaster = Ready(),
        });
        Assert(aoeFallbackFiller.ActionId == MchActionIds.SplitShot,
            $"When Y-axis offset disables Cone AoEs, must cast SplitShot instead of SpreadShot/Bioblaster (got {aoeFallbackFiller.ActionId}).");

        var aoeFallbackOverheat = DeepDungeonMachinistPolicy.Decide(BaseInput(coneWithOffset, level: 60, canWeave: false) with
        {
            IsOverheated = true,
            OverheatRemaining = 6.0f,
            AutoCrossbow = Ready(),
            HeatBlastOrBlazingShot = Ready(),
        });
        Assert(aoeFallbackOverheat.ActionId == MchActionIds.HeatBlast,
            $"When Y-axis offset disables Cone AoEs during Overheat, must cast HeatBlast instead of AutoCrossbow (got {aoeFallbackOverheat.ActionId}).");

        var aoeAllowedOverheat = DeepDungeonMachinistPolicy.Decide(BaseInput(coneNoOffset, level: 60, canWeave: false) with
        {
            IsOverheated = true,
            OverheatRemaining = 6.0f,
            AutoCrossbow = Ready(),
            HeatBlastOrBlazingShot = Ready(),
        });
        Assert(aoeAllowedOverheat.ActionId == MchActionIds.AutoCrossbow,
            $"Without Y-axis offset and 3+ engaged in cone, Overheat should still cast AutoCrossbow (got {aoeAllowedOverheat.ActionId}).");

        // 12. Emergency interrupt (Head Graze) and emergency heal (Second Wind <= 40% HP) bypass normal oGCD weave gate
        var emergencyInterrupt = DeepDungeonMachinistPolicy.Decide(BaseInput(isolated, canWeave: false, canGcd: false) with
        {
            CanEmergencyOgcd = true,
            TargetCastInterruptible = true,
            HeadGraze = Ready(),
        });
        Assert(emergencyInterrupt.ActionId == MchActionIds.HeadGraze,
            $"Emergency interrupt must fire Head Graze even outside normal oGCD weave window (got {emergencyInterrupt.ActionId}).");

        var emergencyHeal = DeepDungeonMachinistPolicy.Decide(BaseInput(isolated, canWeave: false, canGcd: false) with
        {
            CanEmergencyOgcd = true,
            PlayerCurrentHp = 3500,
            PlayerMaxHp = 10000,
            SecondWind = Ready(),
        });
        Assert(emergencyHeal.ActionId == MchActionIds.SecondWind,
            $"Emergency heal at <= 40% HP must fire Second Wind even outside normal oGCD weave window (got {emergencyHeal.ActionId}).");

        // 13. Pre-boss floor with passage open holds Hypercharge until Heat >= 95
        var preBossHoldHeat = DeepDungeonMachinistPolicy.Decide(ddMobInput with
        {
            IsPreBossFloor = true,
            PassageOpen = true,
            Heat = 90,
            Wildfire = Cooling(60f),
            Reassemble = Cooling(30f),
            QueenOrRook = Cooling(10f),
        });
        Assert(preBossHoldHeat.ActionId != MchActionIds.Hypercharge,
            $"Pre-boss floor with passage open must hold Hypercharge at 90 Heat (got {preBossHoldHeat.ActionId}).");

        // 14. Progression item endgame pomander reserve & final-set Steel utilization
        var penultLastStrength = new ProgressionItemSnapshot
        {
            Stage = ProgressionItemStage.Penultimate,
            RemainingMobFloors = 4,
            NextFloorIsMob = true,
            Strength = new(1, true, false),
        };
        Assert(ProgressionItemPolicy.Decide(penultLastStrength).Item == ProgressionItem.None,
            "Penultimate stage (F181-189 / F81-89) must reserve the last Strength pomander for the upcoming Boss floor.");
        Assert(ProgressionItemPolicy.Decide(penultLastStrength with { Strength = new(2, true, false) }).Item == ProgressionItem.Strength,
            "Penultimate stage with 2+ Strength may spend surplus Strength on mob floors.");
        Assert(ProgressionItemPolicy.Decide(penultLastStrength with { Strength = new(2, true, false), PassageOpen = true, NextFloorIsMob = false }).Item == ProgressionItem.None,
            "Must not pop Strength after passage opens right before a Boss floor.");

        var potdFinalSteel = new ProgressionItemSnapshot
        {
            Stage = ProgressionItemStage.Final,
            RemainingMobFloors = 5,
            NextFloorIsMob = true,
            Steel = new(1, true, false),
            AllowFinalSteel = true,
            ReserveFinalBossSteel = false,
        };
        Assert(ProgressionItemPolicy.Decide(potdFinalSteel).Item == ProgressionItem.Steel,
            "PoTD Final stage (F191-199, no F200 boss) must use available Steel when missing.");
        Assert(ProgressionItemPolicy.Decide(potdFinalSteel with { ReserveFinalBossSteel = true }).Item == ProgressionItem.None,
            "Non-PoTD Final stage with a final boss must reserve the last Steel pomander.");
        Assert(ProgressionItemPolicy.Decide(potdFinalSteel with { ReserveFinalBossSteel = true, Steel = new(2, true, false) }).Item == ProgressionItem.Steel,
            "Non-PoTD Final stage with 2+ Steel may spend surplus Steel.");
    }

    private static void TestAutoFoodPolicy()
    {
        Assert(AutoFoodPolicy.RefreshThresholdSeconds == 300f,
            "AutoFood threshold must be fixed at 300 seconds (5 minutes).");
        Assert(!AutoFoodPolicy.IsWithinScope(onlyInDeepDungeonOrFsd: true, fsdActive: false, inDeepDungeon: false),
            "Scoped AutoFood must stay idle outside Deep Dungeon when FSD is not active.");
        Assert(AutoFoodPolicy.IsWithinScope(onlyInDeepDungeonOrFsd: true, fsdActive: true, inDeepDungeon: false),
            "Scoped AutoFood must run while FSD is active (e.g. preparing outside entrance).");
        Assert(AutoFoodPolicy.IsWithinScope(onlyInDeepDungeonOrFsd: true, fsdActive: false, inDeepDungeon: true),
            "Scoped AutoFood must run inside Deep Dungeon.");
        var (hqFallbackIsHq, hqFallbackCount) = AutoFoodPolicy.ResolveAvailableQuality(preferHq: true, fallbackToNq: true, hqCount: 0, nqCount: 12);
        Assert(!hqFallbackIsHq && hqFallbackCount == 12,
            "When HQ is depleted and fallbackToNq is enabled, must fall back to NQ stock.");
        var (noFallbackIsHq, noFallbackCount) = AutoFoodPolicy.ResolveAvailableQuality(preferHq: true, fallbackToNq: false, hqCount: 0, nqCount: 12);
        Assert(noFallbackIsHq && noFallbackCount == 0,
            "When fallbackToNq is disabled, depleted HQ must report 0 available.");

        // No Well Fed -> must eat when idle & item available
        Assert(AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: false, wellFedRemainingSeconds: 0f,
            nowTickMs: 10_000, lastAttemptTickMs: 0),
            "Should eat when Well Fed is absent.");

        // 299s remaining (< 5 min) -> must refresh
        Assert(AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: true, wellFedRemainingSeconds: 299f,
            nowTickMs: 10_000, lastAttemptTickMs: 0),
            "Should refresh food when remaining duration is under 5 minutes.");

        // 301s remaining (>= 5 min) -> must NOT eat on normal floor, MUST eat on Boss floor (< 10 min)!
        Assert(!AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: true, wellFedRemainingSeconds: 301f,
            nowTickMs: 10_000, lastAttemptTickMs: 0),
            "Must not eat food when >= 5 minutes remain on normal floor.");
        Assert(AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: true, wellFedRemainingSeconds: 420f,
            nowTickMs: 10_000, lastAttemptTickMs: 0, isBossFloor: true),
            "Must refresh food when < 10 minutes remain out of combat on a Boss floor.");
        Assert(!AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: true, wellFedRemainingSeconds: 601f,
            nowTickMs: 10_000, lastAttemptTickMs: 0, isBossFloor: true),
            "Must not refresh food when >= 10 minutes remain on a Boss floor.");

        // In combat / Items Prohibited (1094) / retry cooldown / 0 stock -> must NOT eat
        Assert(!AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: true, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: false, wellFedRemainingSeconds: 0f,
            nowTickMs: 10_000, lastAttemptTickMs: 0),
            "Must not eat food while in combat.");

        Assert(!AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: true,
            playerIncapacitated: false, hasWellFed: false, wellFedRemainingSeconds: 0f,
            nowTickMs: 10_000, lastAttemptTickMs: 0),
            "Must not attempt food under Deep Dungeon Item Prohibition (1094).");

        Assert(!AutoFoodPolicy.ShouldAttemptEat(
            enabled: true, selectedItemId: 44178, availableCount: 10,
            isPvP: false, isDead: false, isTransitioning: false, isBusyOrOccupied: false,
            inCombat: false, isCasting: false, actionsBlocked: false, itemsProhibited: false,
            playerIncapacitated: false, hasWellFed: false, wellFedRemainingSeconds: 0f,
            nowTickMs: 11_000, lastAttemptTickMs: 10_000),
            "Must respect 3-second retry cooldown.");
    }

    private static void TestPt90KnockbackPreventionAndAwaitingDisplacementFailsafe()
    {
        var actors = new EncounterActors();
        Vector3 bossPos = new(-314.1421f, 0f, -314.1421f);
        Vector3 playerPos = new(-312.93845f, 0f, -310.93964f);
        actors.Add(new(1, 0) { IsAlly = true, InCombat = true, Position = playerPos });
        actors.Add(new(2, 0x48F5) { IsTargetable = true, InCombat = true, Position = bossPos });
        var t0 = new DateTime(2026, 12, 30, 15, 27, 33, DateTimeKind.Utc);
        var pendingKb = new MechanicPendingDisplacement(41822, 44266, 2, IsPull: false);
        var pendingPull = new MechanicPendingDisplacement(41823, 44082, 2, IsPull: true);

        // 1. FilterPreventedKnockbacks strips pure knockbacks (e.g. PT90 Action 44266) while preserving pulls (PT99 Action 44082)
        var kbForecast = new KnockbackPrediction(
            new DisplacementSource(new WPos(-314, -314), 30, t0.AddSeconds(5), null, default,
                DisplacementKind.DirForward, 0, [], 2, false, 44266, true),
            false, false, 0.5f, 0);
        var pullForecast = new KnockbackPrediction(
            new DisplacementSource(new WPos(-600, -300), 20, t0.AddSeconds(5), null, default,
                DisplacementKind.TowardsOrigin, 2, [], 2, false, 44082, true),
            false, false, 0.5f, 0) { PullSpeed = 20 };
        var filtered = EncounterContext.FilterPreventedKnockbacks([kbForecast, pullForecast]);
        Assert(filtered.Length == 1 && filtered[0].Source.ActionID == 44082,
            "Knockback prevention must filter out knockback forecasts (44266) while keeping pull forecasts (44082).");

        // 2. With KnockbackPrevented = true (PT 71-99 防击退), PT90 Action 44266 pending knockback (IsPull=false)
        //    must NOT trigger AwaitingDisplacement or lock movement!
        var preventedCtx = new EncounterContext { KnockbackPrevented = true };
        preventedCtx.Update(new(t0, 1289, 0, 1, 2, [1], actors)
        {
            PendingDisplacements = [pendingKb]
        });
        var snapPendingPrevented = preventedCtx.Capture();
        Assert(snapPendingPrevented?.Hints?.AwaitingDisplacement != true &&
               (preventedCtx.Restrictions(snapPendingPrevented?.Hints) & ExecutionRestrictions.Movement) == 0,
            "With KnockbackPrevented=true, pending knockback (IsPull=false) must never lock movement.");

        // Pulls (IsPull=true) must still be honored even when KnockbackPrevented=true (within timeout).
        preventedCtx.Update(new(t0.AddSeconds(6.2), 1289, 0, 1, 2, [1], actors)
        {
            PendingDisplacements = [pendingPull]
        });
        var snapPendingPull = preventedCtx.Capture();
        Assert(snapPendingPull?.Hints?.AwaitingDisplacement == true,
            "Pending pull (IsPull=true) must still set AwaitingDisplacement within the failsafe window.");

        // 2. With KnockbackPrevented = false, a stale pending displacement (e.g. knockback immunity / client delay)
        //    may lock briefly within MaxAwaitingDisplacementDuration (1.0s), then MUST release so movement never deadlocks!
        var normalCtx = new EncounterContext { KnockbackPrevented = false };
        normalCtx.Update(new(t0, 1289, 0, 1, 2, [1], actors)
        {
            PendingDisplacements = [pendingKb]
        });
        var snapStart = normalCtx.Capture();
        Assert(snapStart?.Hints?.AwaitingDisplacement == true &&
               (normalCtx.Restrictions(snapStart?.Hints) & ExecutionRestrictions.Movement) != 0,
            "Initially pending displacement without prevention must set AwaitingDisplacement.");

        normalCtx.Update(new(t0.AddMilliseconds(500), 1289, 0, 1, 2, [1], actors)
        {
            PendingDisplacements = [pendingKb]
        });
        var snapMid = normalCtx.Capture();
        Assert(snapMid?.Hints?.AwaitingDisplacement == true,
            "Pending displacement at 0.5s must remain within the 1.0s failsafe window.");

        normalCtx.Update(new(t0.AddMilliseconds(1100), 1289, 0, 1, 2, [1], actors)
        {
            PendingDisplacements = [pendingKb]
        });
        var snapTimedOut = normalCtx.Capture();
        Assert(snapTimedOut?.Hints?.AwaitingDisplacement != true &&
               (normalCtx.Restrictions(snapTimedOut?.Hints) & ExecutionRestrictions.Movement) == 0,
            "Stale pending displacement exceeding 1.0s must release AwaitingDisplacement and unlock movement.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
