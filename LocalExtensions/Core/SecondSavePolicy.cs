namespace DeepDungeon.Fsd.Core;

public enum SecondSaveAction { Stop, Complete, Create, Resume, Rebuild }

public static class SecondSavePolicy
{
    public static int Target(FarmingPlan plan) => plan.EndFloor ??
        (plan.IsProgression ? plan.MaxFloor : plan.StartFloor + 9);

    public static bool IsTargetPreserved(FarmingPlan plan, SaveSlotSnapshot slot)
    {
        if (slot.Empty || slot.FailedRun) return false;
        int target = Target(plan);
        if (target >= plan.MaxFloor && slot.CompletedRun) return true;
        return slot.StartFloor > target && (slot.Enterable || slot.CompletedRun);
    }

    public static int ResolveSecondSaveStart(FarmingPlan plan, int target)
    {
        if (plan.ManagedContinuation && plan.IsProgression)
        {
            return FreeExplorationPolicy.NewSaveStarts(plan.DungeonId).Contains(plan.SecondSaveStart) &&
                plan.SecondSaveStart + 9 <= target
                ? plan.SecondSaveStart
                : TaskContinuationPolicy.HighestStartAtOrBelow(plan.DungeonId, target);
        }
        return plan.StartFloor;
    }

    public static SecondSaveAction Decide(FarmingPlan plan, SaveSlotSnapshot slot, out int start)
    {
        start = 0;
        if (!TaskContinuationPolicy.Dual(plan) || slot.Index is < 0 or > 1) return SecondSaveAction.Stop;
        int target = Target(plan);
        if (slot.Empty)
        {
            if (!slot.Enterable || slot.StartFloor != 0 || slot.FailedRun || slot.CompletedRun)
                return SecondSaveAction.Stop;
            start = ResolveSecondSaveStart(plan, target);
            return start > 0 ? SecondSaveAction.Create : SecondSaveAction.Stop;
        }
        if (slot.RowFingerprint is not { Length: 64 } || string.IsNullOrWhiteSpace(slot.Identity) ||
            slot.StartFloor < 1 || slot.StartFloor > plan.MaxFloor + 1 || slot.CompletedRun && slot.FailedRun)
            return SecondSaveAction.Stop;
        // StartFloor is the next playable floor. Keep the slot untouched if it already holds a completed target save.
        if (IsTargetPreserved(plan, slot)) return SecondSaveAction.Complete;
        // Any other occupied save (earlier floor, failed run, different job/progress) is cleared first,
        // then rebuilt fresh from the configured starting floor until reaching target.
        start = ResolveSecondSaveStart(plan, target);
        return start > 0 ? SecondSaveAction.Rebuild : SecondSaveAction.Stop;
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
