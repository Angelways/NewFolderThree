namespace DeepDungeon.Fsd.Core;

public readonly record struct FarmingAttemptResult(int EntryFloor, bool DutyCompleted,
    bool DutyFailed, bool HarvestCompleted, bool Aborted);

public readonly record struct FarmingSessionDecision(bool CountCycle, int NextFloor,
    bool DeleteOwnedSave, bool RecoverFailure, string Error)
{
    public bool StopAfterAttempt { get; init; }
}

public static class FarmingSessionPolicy
{
    public static bool ShouldStayAfterTerminalReward(FarmingPlan plan, int targetCycles, bool infinite, bool pauseRequested) =>
        plan.HoldAfterClear || !pauseRequested && plan.StopAfterFloor == null && !infinite && targetCycles == 1;

    public static bool ReachedStopBoundary(FarmingPlan plan, in FarmingAttemptResult result) =>
        plan.IsProgression && plan.StopAfterFloor is { } limit &&
        result.DutyCompleted && !result.DutyFailed && !result.Aborted && result.EntryFloor + 9 >= limit;

    // Normal summit keeps its dedicated restart toggle; other modes use the upstream retry toggle.
    public static bool RetriesAfterFailure(FarmingPlan plan) =>
        !TaskContinuationPolicy.PreserveSave(plan) && (plan.Mode == FarmingMode.NormalSummit
            ? plan.RestartSummitAfterFailure
            : plan.ContinueOnFailure);

    public static FarmingSessionDecision Decide(FarmingPlan plan, in FarmingAttemptResult result)
    {
        var decision = DecideMode(plan, result);
        return TaskContinuationPolicy.ApplyRetention(plan, result, decision);
    }

    private static FarmingSessionDecision DecideMode(FarmingPlan plan, in FarmingAttemptResult result)
    {
        if (TaskContinuationPolicy.Dual(plan) && plan.Mode == FarmingMode.Hoard && !plan.RelicMaterial &&
            result.EntryFloor < plan.StartFloor && result.DutyCompleted && !result.DutyFailed && !result.Aborted)
            return new(false, result.EntryFloor + 10, false, false, string.Empty);
        if (plan.RelicMaterial) return RelicFarmingPolicy.Decide(plan, result);
        if (plan.FreeExploration) return FreeExplorationPolicy.Decide(plan, result);
        bool ownsSave = TaskContinuationPolicy.CanDeleteSave(plan);
        if (plan.HoldOnFailure && (result.DutyFailed || result.Aborted))
            return new(false, result.EntryFloor, false, false, "診斷已停止；保留副本與存檔，等待人工處理。");
        if (result.Aborted && plan.ContinuesExistingProgress)
            return new(false, result.EntryFloor, false, false, "接續攻略已中止；保留原存檔，未自動刪除或重開。");
        if (result.DutyFailed)
        {
            if (plan.ContinuesExistingProgress)
                return new(false, result.EntryFloor, false, false, "接續攻略失敗；已停止並保留原存檔。");
            if (TaskContinuationPolicy.PreserveSave(plan))
                return new(false, result.EntryFloor, false, false, "已有存檔攻略未正常完成；保留原檔並停止，不刪檔、不換檔、不自動重開。");
            if (RetriesAfterFailure(plan))
                return new(false, ownsSave ? plan.StartFloor : 0, ownsSave, true, string.Empty);
            return plan.Mode == FarmingMode.NormalSummit
                ? new(false, result.EntryFloor, false, false, "攻略失敗；已停用失敗後重新開始。")
                : new(false, result.EntryFloor, false, false, "本次攻略失敗，未計完成次數。");
        }
        if (result.Aborted)
            return new(false, plan.StartFloor, ownsSave, false, "本次入本已中止，未計完成次數。");
        if (plan.ReusesSave)
            return new(result.HarvestCompleted, 0, false, false,
                result.HarvestCompleted ? string.Empty : "採集未正常收尾，未計完成次數。");
        if (!result.DutyCompleted)
            return new(false, result.EntryFloor, false, false, "未觀測到通關或敗北；保留存檔，停止接續。");
        if (plan.IsProgression)
        {
            int terminalEntry = plan.TerminalEntryFloor;
            int minFloor = TaskContinuationPolicy.MinimumFloor(plan);
            if (result.EntryFloor < minFloor || result.EntryFloor > terminalEntry || result.EntryFloor % 10 != 1)
                return new(false, result.EntryFloor, false, false, "攻略起點無效，停止接續。");
            return result.EntryFloor >= terminalEntry
                ? new(true, ownsSave ? plan.StartFloor : result.EntryFloor, ownsSave, false, string.Empty)
                : new(false, result.EntryFloor + 10, false, false, string.Empty);
        }
        return new(true, plan.StartFloor, ownsSave, false, string.Empty);
    }
}
