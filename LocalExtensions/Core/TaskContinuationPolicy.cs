using System.Text.Json.Serialization;

namespace DeepDungeon.Fsd.Core;

public sealed partial record FarmingPlan
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ManagedContinuation { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepSave { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ContinuationStartFloor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SecondSaveStart { get; init; }
}

/// <summary>One authority for save retention, mode attachment and next-cycle origin.</summary>
public static class TaskContinuationPolicy
{
    public static int RetainedCycles(int cycles) => cycles == 2 ? 2 : 1;

    public static bool Dual(FarmingPlan plan) => plan.KeepSave && plan.TargetCycles == 2 &&
        !plan.Infinite && !plan.ReusesSave && !plan.ContinuesExistingProgress &&
        (!plan.ExternalSave || plan.ManagedContinuation);

    public static bool PreserveSave(FarmingPlan p) => p.KeepSave || p.ContinuesExistingProgress ||
        p.ExternalSave && !p.ManagedContinuation;

    public static bool CanDeleteSave(FarmingPlan p) => !PreserveSave(p) && !p.ReusesSave && p.SaveUse == SaveUse.Create;

    public static int MinimumFloor(FarmingPlan p) => Dual(p) && p.FreeExploration ? 1 : p.ManagedContinuation
        ? Math.Min(p.StartFloor, p.ContinuationStartFloor ?? p.StartFloor) : p.StartFloor;

    public static int HighestStartAtOrBelow(uint dungeon, int end) =>
        FreeExplorationPolicy.NewSaveStarts(dungeon).Where(x => x + 9 <= end).DefaultIfEmpty(0).Max();

    public static FarmingPlan WithRetention(FarmingPlan p, bool keep) => p with
    {
        KeepSave = keep,
        TargetCycles = keep ? (p.ReusesSave ? 1 : RetainedCycles(p.TargetCycles)) : p.TargetCycles,
        Infinite = !keep && p.Infinite
    };

    public static bool ValidateMode(FarmingPlan p, int entry, out string error)
    {
        error = p.DungeonId is not (1 or 2 or 3 or 4) || entry < 1 || entry > p.TerminalEntryFloor || entry % 10 != 1
            ? "目前地宮或樓層無法續打。"
            : p.ContinuesExistingProgress || p.StopAfterFloor.HasValue || p.HoldOnFailure || p.HoldAfterClear
                ? "此任務不能混用診斷或單組接管設定。"
            : p.RelicMaterial && !RelicFarmingPolicy.ContainsEntry(p, entry)
                ? $"強化／聚魔柄只能在所選的 {p.StartFloor}–{RelicFarmingPolicy.GetEndFloor(p)} 層繼續。"
            : p.FreeExploration && (p.EndFloor is not { } end || end < entry + 9)
                ? "自由探索的結束樓層不能低於目前十層組。"
            : !p.RelicMaterial && !p.FreeExploration && p.Mode == FarmingMode.Hoard && entry != p.StartFloor
                ? $"挖寶模式只能在所選的 {p.StartFloor}–{p.StartFloor + 9} 層繼續。"
            : p.ReusesSave && entry > 21
                ? "此採集模式只能在 1–30 層繼續。"
            : string.Empty;
        return error.Length == 0;
    }

    public static FarmingSessionDecision ApplyRetention(FarmingPlan p, in FarmingAttemptResult r,
        FarmingSessionDecision decision)
    {
        if (!PreserveSave(p)) return decision;
        if (r.DutyFailed || r.Aborted)
            return new(false, r.EntryFloor, false, false, "本輪未完成；保留存檔並停止。") { StopAfterAttempt = true };
        return decision with
        {
            DeleteOwnedSave = false,
            RecoverFailure = false,
            StopAfterAttempt = decision.CountCycle && !Dual(p) || decision.StopAfterAttempt
        };
    }
}
