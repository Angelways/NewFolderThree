using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.Runtime.Entry;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Scenarios;

internal sealed partial class FarmingScenario
{
    private DungeonEntryController? _secondReader;
    private PreparedSaveBinding? _secondSource;
    private GenericDeleteSaveFlow? _secondDelete;
    private bool _secondAlreadyComplete;
    private bool _stopAfterAttempt;
    private ulong _secondCharacter;
    private uint _secondJob;

    private Func<SaveSlotSnapshot, bool>? BuildProtectedSlotPredicate() =>
        session.Plan.KeepSave
            ? slot => session.IsPausedSlotProtected?.Invoke(slot.Index) == true ||
                      session.FirstPreservedSlot == slot.Index ||
                      SecondSavePolicy.IsTargetPreserved(session.Plan, slot)
            : null;

    private bool PrepareSecondSave(RunContext ctx, IFramework framework)
    {
        int index = session.PendingSecondSlot!.Value;
        if (_secondReader == null)
        {
            _secondCharacter = Service.PlayerState.ContentId;
            _secondJob = Service.LocalPlayer?.ClassJob.RowId ?? 0;
            if (_secondCharacter == 0 || _secondJob == 0) return false;
            _secondSource = new(maxFloor: session.Plan.MaxFloor) { InspectSlot = index };
            _secondReader = new(_dungeon, session.Plan.StartFloor, prepared: _secondSource, verifyOnly: true);
            _secondReader.Prepare(ctx);
        }
        if (_secondCharacter != Service.PlayerState.ContentId || _secondJob != Service.LocalPlayer?.ClassJob.RowId)
        {
            FinishPause(ctx, "角色或職業變更，停止切換存檔。", error: true);
            return false;
        }
        var result = _secondReader.Update();
        if (result.Outcome == EntryOutcome.Pending) return false;
        if (result.Outcome != EntryOutcome.SourceVerified || _secondSource?.Pinned is not { } slot)
        {
            FinishPause(ctx, "無法核對另一存檔，已停止。", error: true);
            return false;
        }
        var action = SecondSavePolicy.Decide(session.Plan, slot, out int start);
        if (action == SecondSaveAction.Stop)
        {
            FinishPause(ctx, "另一存檔狀態無法確認，已保檔停止。", error: true);
            return false;
        }
        if (action == SecondSaveAction.Complete)
        {
            _secondAlreadyComplete = CountsAsCycle = _complete = true;
            _stopAfterAttempt = true;
            ctx.StatusLine = $"存檔 {index + 1} 已達目標，兩檔完成。";
            return false;
        }
        if (action == SecondSaveAction.Rebuild)
        {
            if (_secondDelete == null)
            {
                _secondDelete = new(_dungeon, index, rows =>
                    SecondSavePolicy.CanRebuild(session.Plan, slot, rows)
                        ? null : "另一槽存檔內容已變更，停止清空。");
                _secondDelete.Prepare(ctx);
            }
            if (!_secondDelete.Update(framework) || ctx.StatusIsError) return false;
        }
        ctx.RecordDiagnostic?.Invoke("second-save-selected", new { index, start, action = action.ToString() });
        session.SelectSecondSave(slot, start, action != SecondSaveAction.Resume);
        return true;
    }
}
