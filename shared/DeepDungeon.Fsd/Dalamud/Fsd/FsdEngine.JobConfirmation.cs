using Dalamud.Bindings.ImGui;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.GameState;

namespace DeepDungeon.Fsd.Dalamud;

internal partial class FsdEngine
{
    private const string FarmingJobPopup = "職業建議###fsd_farming_job";
    private const string ResumeJobPopup = "職業建議###fsd_resume_job";
    private const string DebugJobPopup = "職業建議###fsd_debug_job";
    private JobConfirmation? _pendingFarmingJob, _pendingResumeJob, _pendingDebugJob;

    private sealed record JobConfirmation(ulong Character, uint Job, Action Continue);

    private static void ConfirmPilgrimsJob(uint dungeonId, Action start, string popup, ref JobConfirmation? pending)
    {
        ulong character = Service.PlayerState.ContentId;
        uint job = Service.LocalPlayer?.ClassJob.RowId ?? 0;
        if (dungeonId != DungeonCatalog.PilgrimsTraverse.DungeonId || job is 25 or PotdMachinistActionPolicy.MachinistJobId)
        {
            start();
            return;
        }

        pending = new JobConfirmation(character, job, start);
        ImGui.OpenPopup(popup);
    }

    private static void DrawPilgrimsJobConfirmation(string popup, ref JobConfirmation? pending, bool startDisabled)
    {
        if (!ImGui.IsPopupOpen(popup))
        {
            pending = null;
            return;
        }
        if (!ImGui.BeginPopupModal(popup, ImGuiWindowFlags.AlwaysAutoResize)) return;

        Action? start = null;
        try
        {
            if (pending is not { } request || request.Character != Service.PlayerState.ContentId ||
                request.Job != (Service.LocalPlayer?.ClassJob.RowId ?? 0))
            {
                pending = null;
                ImGui.CloseCurrentPopup();
                return;
            }

            ImGui.TextUnformatted("朝聖交錯路推薦使用黑魔法師或機工士。");
            ImGui.TextUnformatted("目前職業不在推薦名單內，是否繼續？");
            ImGui.Spacing();
            bool cancel = ImGui.Button("取消");
            ImGui.SameLine();
            ImGui.BeginDisabled(startDisabled || request.Job == 0 || request.Character == 0);
            bool confirm = ImGui.Button("確定");
            ImGui.EndDisabled();
            if (cancel || confirm)
            {
                if (confirm) start = request.Continue;
                pending = null;
                ImGui.CloseCurrentPopup();
            }
        }
        finally
        {
            ImGui.EndPopup();
        }

        start?.Invoke();
    }
}
