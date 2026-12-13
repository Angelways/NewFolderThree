namespace DeepDungeon.Fsd.Core;

/// <summary>
/// Ensures active floor hazard avoidance preempts hoard probing and chest travel
/// so treasure routing never fights AoE evasion or dispatches chest interaction mid-dodge.
/// </summary>
public static class HoardHazardPriorityPolicy
{
    public const int HazardAvoidancePriority = 0;

    public static bool IsHoardOrChestObjective(FloorObjectiveKind objective) =>
        objective is FloorObjectiveKind.DiscoverHoard
            or FloorObjectiveKind.CompleteKnownHoard
            or FloorObjectiveKind.OpenVisibleBandedChest
            or FloorObjectiveKind.OpenPlannedChest;

    public static bool ShouldPreemptObjective(
        bool planForHazards,
        bool playerDead,
        FloorObjectiveKind objective) =>
        planForHazards && !playerDead && IsHoardOrChestObjective(objective);

    public static bool ShouldFreezeWorkSwitch(
        bool planForHazards,
        bool playerDead,
        FloorObjectiveKind currentObjective) =>
        ShouldPreemptObjective(planForHazards, playerDead, currentObjective);
}
