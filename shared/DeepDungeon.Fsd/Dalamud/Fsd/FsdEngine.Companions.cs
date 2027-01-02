using global::Dalamud.Bindings.ImGui;
using System.Numerics;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Dalamud.Items;

namespace DeepDungeon.Fsd.Dalamud;

internal partial class FsdEngine
{
    private DateTime _nextCompanionCheck;
    private readonly string[] _recoveryPotionNames = new string[DungeonCatalog.All.Length];
    private readonly int?[] _recoveryPotionCounts = new int?[DungeonCatalog.All.Length];

    public void DrawCompanionSettings()
    {
        if (DateTime.UtcNow >= _nextCompanionCheck)
        {
            _nextCompanionCheck = DateTime.UtcNow.AddSeconds(1);
            for (int i = 0; i < DungeonCatalog.All.Length; i++)
            {
                var dungeon = DungeonCatalog.All[i];
                var item = ItemManager.GetOrRegister(dungeon.RecoveryPotionItemId);
                _recoveryPotionNames[i] = item.IsValid ? item.Name : dungeon.RecoveryPotionName;
                _recoveryPotionCounts[i] = Service.LocalPlayer != null &&
                    DeepDungeonLootTracker.TryGetItemCount(dungeon.RecoveryPotionItemId, out int count, out _)
                    ? count : null;
            }
        }

        ImGui.TextColored(new Vector4(0.91f, 0.72f, 0.32f, 1f), "恢復藥");
        ImGui.Spacing();
        if (ImGui.BeginTable("##FsdRecoveryPotionsGrid", 4, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            var dl = ImGui.GetWindowDrawList();
            for (int i = 0; i < _recoveryPotionCounts.Length; i++)
            {
                ImGui.TableSetColumnIndex(i);
                var availW = MathF.Max(80f, ImGui.GetContentRegionAvail().X - 2f);
                float cellH = MathF.Round(ImGui.GetFrameHeight() + 4f);
                var pos = ImGui.GetCursorScreenPos();
                var min = new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y));
                var max = min + new Vector2(MathF.Round(availW), cellH);

                dl.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.09f, 0.075f, 0.05f, 1f)));
                dl.AddRect(min, max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.075f, 0.06f, 0.04f, 1f)), 0f, ImDrawFlags.None, 2f);
                dl.AddRect(min + new Vector2(1f, 1f), max - new Vector2(1f, 1f), ImGui.ColorConvertFloat4ToU32(new Vector4(0.28f, 0.22f, 0.14f, 1f)), 0f, ImDrawFlags.None, 1f);

                string name = _recoveryPotionNames[i] ?? "-";
                string countText = _recoveryPotionCounts[i] is int count ? count.ToString() : "-";
                uint countCol = _recoveryPotionCounts[i] is int c && c < 20
                    ? ImGui.ColorConvertFloat4ToU32(new Vector4(0.95f, 0.45f, 0.45f, 1f))
                    : ImGui.ColorConvertFloat4ToU32(new Vector4(1.00f, 0.95f, 0.54f, 1f));

                var nameSz = ImGui.CalcTextSize(name);
                var countSz = ImGui.CalcTextSize(countText);
                float textY = MathF.Round(min.Y + (cellH - nameSz.Y) * 0.5f);

                dl.PushClipRect(min + new Vector2(4f, 0f), new Vector2(max.X - countSz.X - 10f, max.Y), true);
                dl.AddText(new Vector2(MathF.Round(min.X + 8f), textY), ImGui.ColorConvertFloat4ToU32(new Vector4(0.96f, 0.90f, 0.76f, 1f)), name);
                dl.PopClipRect();

                dl.AddText(new Vector2(MathF.Round(max.X - countSz.X - 8f), textY), countCol, countText);
                ImGui.Dummy(new Vector2(availW, cellH));
            }
            ImGui.EndTable();
        }
    }
}
