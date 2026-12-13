using System.Numerics;
using System.Text.Json;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Runtime;
using DeepDungeon.MechanicGeometry;
using MasterPlayer.MechanicRuntime;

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
        Console.WriteLine($"NewFolderThree contract tests: {passed} passed");
        return 0;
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
                    $"Force move must be available in dungeon {dungeon} floor {floor}.");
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
        foreach (var (dungeon, maxFloor) in new (uint, int)[] { (1, 200), (2, 100) })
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
               !CurrentDutyContinuationPolicy.TryCreate(2, 101, out _, out _),
            "Only valid floors in PotD and Heaven-on-High can use current-duty continuation.");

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
            bool expected = floor % 10 != 0;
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

        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(0, 1),
            "Unknown dungeons must not enable PotD speed adjustment.");
        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(1, 0) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(1, 201),
            "Floors outside the PotD 1-200 range must not enable speed adjustment.");
        Assert(!PotdMovementSpeedPolicy.IsEligibleFloor(2, 0) &&
               !PotdMovementSpeedPolicy.IsEligibleFloor(2, 101),
            "Floors outside the Heaven-on-High 1-100 range must not enable speed adjustment.");

        Assert(PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 11, 9f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(2, 91, 9f, 6f, 0.5f, true) == 9f,
            "An effective native target speed must reach navigation without applying the multiplier twice.");
        Assert(PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 11, 0f, 6f, 0.5f, true) == 9f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(2, 91, 0f, 0f, 0.5f, true) == 9f,
            "Without a native target speed, estimate from the base or default speed and the configured multiplier.");
        Assert(PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 10, 0f, 6f, 0.5f, true) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(2, 100, 0f, 6f, 0.5f, true) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(3, 11, 0f, 6f, 0.5f, true) == 6f &&
               PotdMovementSpeedPolicy.EstimateNavigationSpeed(1, 11, 0f, 6f, 0.5f, false) == 6f,
            "Navigation must use the unadjusted fallback speed outside active non-boss floors.");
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
            using var manager = new DetailedMapCatalogManager(configRoot, options);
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
            FarmingPlan.TryCreate(FarmingMode.DeepProgression, SaveUse.Create, 21,
            1, false, false, true, true, false, out var eo21, out _, 3) && eo21 != null &&
            FarmingPlan.TryCreate(FarmingMode.NormalSummit, SaveUse.Create, 21,
            1, false, false, true, true, false, out var eoSummit, out _, 3) && eoSummit != null,
            "Eureka Orthos must support DeepProgression from 1/21 and NormalSummit from 21.");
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

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
