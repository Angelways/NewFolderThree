namespace DeepDungeon.Fsd.Core;

public enum SecondSaveAction { Stop, Complete, Create, Resume, Rebuild }

public static class SecondSavePolicy
{
    public static int Target(FarmingPlan plan) => plan.EndFloor ??
        (plan.IsProgression ? plan.MaxFloor : plan.StartFloor + 9);

    public static SecondSaveAction Decide(FarmingPlan plan, SaveSlotSnapshot slot, out int start)
    {
        start = 0;
        if (!TaskContinuationPolicy.Dual(plan) || slot.Index is < 0 or > 1) return SecondSaveAction.Stop;
        int target = Target(plan);
        if (slot.Empty)
        {
            if (!slot.Enterable || slot.StartFloor != 0 || slot.FailedRun || slot.CompletedRun)
                return SecondSaveAction.Stop;
            start = plan.StartFloor;
            if (plan.ManagedContinuation && plan.IsProgression)
            {
                start = FreeExplorationPolicy.NewSaveStarts(plan.DungeonId).Contains(plan.SecondSaveStart) &&
                    plan.SecondSaveStart + 9 <= target ? plan.SecondSaveStart :
                    TaskContinuationPolicy.HighestStartAtOrBelow(plan.DungeonId, target);
            }
            return SecondSaveAction.Create;
        }
        if (slot.RowFingerprint is not { Length: 64 } || string.IsNullOrWhiteSpace(slot.Identity) ||
            slot.StartFloor < 1 || slot.StartFloor > plan.MaxFloor + 1 || slot.CompletedRun && slot.FailedRun)
            return SecondSaveAction.Stop;
        // StartFloor is the next playable floor. A failed attempt on the target floor is not a clear.
        if (slot.CompletedRun || slot.StartFloor > target) return SecondSaveAction.Complete;
        if (slot.FailedRun && !slot.Enterable)
        {
            start = TaskContinuationPolicy.HighestStartAtOrBelow(plan.DungeonId, target);
            return start > 0 ? SecondSaveAction.Rebuild : SecondSaveAction.Stop;
        }
        if (!slot.Enterable || slot.FailedRun || slot.StartFloor % 10 != 1) return SecondSaveAction.Stop;
        start = slot.StartFloor;
        return SecondSaveAction.Resume;
    }

    public static bool CanRebuild(FarmingPlan plan, SaveSlotSnapshot expected, IReadOnlyList<SaveSlotSnapshot> rows) =>
        TryRead(rows, expected.Index, out var fresh) && fresh == expected &&
        Decide(plan, fresh, out _) == SecondSaveAction.Rebuild;

    public static bool TryRead(IReadOnlyList<SaveSlotSnapshot> slots, int index, out SaveSlotSnapshot slot)
    {
        slot = default;
        if (index is < 0 or > 1 || slots.Count != 2 ||
            !slots.Any(s => s.Index == 0) || !slots.Any(s => s.Index == 1)) return false;
        slot = slots.Single(s => s.Index == index);
        return true;
    }
}
