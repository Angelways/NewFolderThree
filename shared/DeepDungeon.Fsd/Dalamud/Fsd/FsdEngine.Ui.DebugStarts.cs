using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.GameState;
using global::Dalamud.Bindings.ImGui;

namespace DeepDungeon.Fsd.Dalamud;

internal partial class FsdEngine
{
    private static readonly int[] PilgrimsDebugStartFloors = [1, 21, 31, 51, 71];
    private string? _debugStartNotice;

    private void DrawPilgrimsDebugStarts()
    {
        ImGui.Text("朝聖交錯路測試起點");
        ImGui.TextWrapped("從指定樓層建立新存檔並挑戰至 100 層。請在入口 NPC 附近使用，並準備空的存檔槽位。");
        bool startDisabled = _ddHost?.FsdActive == true || DeepDungeonHelper.IsInDeepDungeon();
        ImGui.BeginDisabled(startDisabled);
        foreach (var floor in PilgrimsDebugStartFloors)
        {
            if (floor != 1) ImGui.SameLine();
            if (ImGui.Button($"從第 {floor} 層開始##pt_debug_start_{floor}"))
            {
                // Keep normal challenge runs starting at one; these buttons use
                // the existing run-only diagnostic checkpoint route.
                var request = new FsdFarmingRequest(FarmingMode.DeepProgression, SaveUse.Create,
                    1, 1, false, new FarmingTargets(false, true, true, false),
                    new FsdStartRequest(StopAfterFloor: 100, DiagnosticStartFloor: floor,
                        Scenario: FsdStartScenario.Farming));
                ConfirmPilgrimsJob(request.DungeonId, () =>
                {
                    _debugStartNotice = TryStartFarming(request, out var error)
                        ? $"已啟動死靈術士模式，從第 {floor} 層挑戰至 100 層。"
                        : $"啟動失敗：{error}";
                }, DebugJobPopup, ref _pendingDebugJob);
            }
        }
        ImGui.EndDisabled();
        DrawPilgrimsJobConfirmation(DebugJobPopup, ref _pendingDebugJob, startDisabled);
        if (_debugStartNotice != null) ImGui.TextWrapped(_debugStartNotice);
        ImGui.Separator();
    }
}
