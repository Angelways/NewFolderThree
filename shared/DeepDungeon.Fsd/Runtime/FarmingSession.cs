using DeepDungeon.Fsd.Core;

namespace DeepDungeon.Fsd.Runtime;

internal sealed partial class FarmingSession(FarmingPlan plan, int ownedSlot = -1, int? continuationSlot = null)
{
    public FarmingPlan Plan { get; private set; } = plan;
    public void SetContinueOnFailure(bool enabled) => Plan = Plan with { ContinueOnFailure = enabled };
    public PreparedSaveBinding Source { get; private set; } = new(maxFloor: plan.MaxFloor);
    public bool BandedEnabled { get; private set; } = plan.BandedEnabled;
    public bool OpenGold { get; private set; } = plan.OpenGold;
    public bool OpenSilver { get; private set; } = plan.OpenSilver;
    public bool OpenBronze { get; private set; } = plan.OpenBronze;
    public int NextFloor { get; private set; } = plan.StartFloor;
    public int OwnedSlot { get; private set; } = ownedSlot;
    public int? SourceSlot => OwnedSlot >= 0 ? OwnedSlot : continuationSlot;
    public int Failures { get; private set; }
    internal bool SecondSave { get; set; }
    internal int? FirstPreservedSlot { get; private set; }
    internal int? PendingSecondSlot { get; private set; }
    internal int? RequiredEmptySlot { get; private set; }

    internal void QueueSecondSave(int first)
    {
        if (first is < 0 or > 1 || SecondSave || !TaskContinuationPolicy.Dual(Plan))
            throw new InvalidOperationException("無法確認第一個存檔。");
        SecondSave = true;
        FirstPreservedSlot = first;
        PendingSecondSlot = 1 - first;
        OwnedSlot = -1;
        Source = new(maxFloor: Plan.MaxFloor);
    }

    internal void SelectSecondSave(SaveSlotSnapshot slot, int start, bool create)
    {
        if (PendingSecondSlot != slot.Index) throw new InvalidOperationException("另一存檔槽位已變更。");
        NextFloor = start;
        PendingSecondSlot = null;
        if (create) RequiredEmptySlot = slot.Index;
        else
        {
            OwnedSlot = slot.Index;
            Source.PinCheckpoint(slot);
        }
    }
    public int Discoveries { get; private set; }
    public Func<SaveSlotSnapshot, string?>? PersistPause { get; set; }
    public Func<int, bool>? IsPausedSlotProtected { get; set; }
    public Func<string?>? ConfirmResume { get; private set; }
    public Action<string>? RejectResumeSource { get; private set; }
    public ulong? ResumeCharacter { get; private set; }

    public void RestoreCheckpoint(SaveSlotSnapshot slot, int failures, ulong character, Func<string?> confirmResume,
        Action<string> rejectResumeSource)
    {
        NextFloor = slot.StartFloor;
        OwnedSlot = slot.Index;
        Failures = failures;
        Source.PinCheckpoint(slot);
        ConfirmResume = confirmResume;
        RejectResumeSource = rejectResumeSource;
        ResumeCharacter = character;
    }

    public void MarkResumed()
    {
        Source.ReleaseCheckpointPin();
        ConfirmResume = null;
        RejectResumeSource = null;
        ResumeCharacter = null;
    }

    public bool TrySetTargets(in FarmingTargets targets)
    {
        if (Plan.RelicMaterial && !targets.Silver) return false;
        if (!Plan.FreeExploration && !(Plan.ManagedContinuation && Plan.IsProgression && !targets.Hoard) &&
            !FarmingTargetPolicy.IsValid(Plan.Mode, targets)) return false;
        BandedEnabled = targets.Hoard;
        OpenGold = targets.Gold;
        OpenSilver = targets.Silver;
        OpenBronze = targets.Bronze;
        return true;
    }

    public PreparedSaveBinding PrepareSource()
    {
        Source.ConfigureForEntry(Plan.ReusesSave, Plan.SaveUse == SaveUse.Prepared ? null : NextFloor,
            SourceSlot, Plan.MaxFloor);
        return Source;
    }

    public bool BindContinuationSave()
    {
        if (Source.Pinned is not { Index: 0 or 1 } source || SourceSlot != source.Index)
            return false;
        OwnedSlot = source.Index;
        return true;
    }

    public bool BindCreatedSave(int slot)
    {
        OwnedSlot = slot;
        if (slot >= 0) RequiredEmptySlot = null;
        return slot >= 0;
    }

    public void ConfirmOwnedSaveDeleted()
    {
        OwnedSlot = -1;
        Source = new PreparedSaveBinding(maxFloor: Plan.MaxFloor);
    }

    public void CompleteAttempt(in FarmingSessionDecision decision, int discoveries)
    {
        NextFloor = decision.NextFloor;
        Discoveries += discoveries;
        if (decision.RecoverFailure) Failures++;
    }
}

internal sealed class PreparedSaveBinding
{
    public SaveSlotSnapshot? Pinned { get; private set; }
    public bool Reusable { get; private set; }
    public int? ExpectedFloor { get; private set; }
    public int? RequiredSlot { get; private set; }
    public int MaxFloor { get; private set; }
    public bool RequireCheckpointMatch { get; private set; }
    internal int? FailedAttemptFloor { get; init; }
    internal int? InspectSlot { get; init; }
    public string Description => Pinned is { } value ? $"存檔 {value.Index + 1}，起點 {value.StartFloor} 層" : "唯一存檔待讀取";

    public PreparedSaveBinding(bool reusable = false, int? expectedFloor = null, int? requiredSlot = null, int maxFloor = 100) =>
        ConfigureForEntry(reusable, expectedFloor, requiredSlot, maxFloor);

    public void ConfigureForEntry(bool reusable, int? expectedFloor, int? requiredSlot, int maxFloor = 100)
    {
        Reusable = reusable;
        ExpectedFloor = expectedFloor;
        RequiredSlot = requiredSlot;
        MaxFloor = maxFloor;
    }

    public void PinCheckpoint(SaveSlotSnapshot slot)
    {
        Pinned = slot;
        RequireCheckpointMatch = true;
    }

    public void ReleaseCheckpointPin() => RequireCheckpointMatch = false;

    public bool Observe(IReadOnlyList<SaveSlotSnapshot> slots, out SaveSlotSnapshot source, out string error)
    {
        if (InspectSlot is { } index)
        {
            error = "無法核對另一存檔槽位。";
            if (!SecondSavePolicy.TryRead(slots, index, out source)) return false;
            Pinned = source;
            error = string.Empty;
            return true;
        }
        if (FailedAttemptFloor is { } failedEntry)
        {
            if (!FailedAttemptRecoveryPolicy.TryResolve(slots, RequiredSlot ?? -1, failedEntry, Pinned, out source, out error)) return false;
            Pinned = source;
            return true;
        }
        if (!PreparedSavePolicy.TryResolve(slots, Reusable ? Pinned : null, Reusable,
                ExpectedFloor, out source, out error, RequiredSlot, MaxFloor)) return false;
        if (RequireCheckpointMatch && source != Pinned)
        {
            error = "存檔內容與暫停時的紀錄不符，無法繼續。";
            return false;
        }
        // Non-reusable progress is permitted to advance only to the explicitly expected floorset.
        if (Pinned.HasValue && source.Index != Pinned.Value.Index)
        {
            error = "來源存檔槽位已變更；已停止。";
            return false;
        }
        if (Pinned is { } pinned && (source.Identity != pinned.Identity ||
            ((!ExpectedFloor.HasValue || pinned.StartFloor == ExpectedFloor.Value) && source.Progress != pinned.Progress)))
        {
            error = "來源存檔內容已變更；已停止。";
            return false;
        }
        Pinned = source;
        return true;
    }
}
