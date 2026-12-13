using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace NewFolderThree;

internal sealed partial class CombatRecovery
{
    public void Draw()
    {
        ImGui.TextWrapped("支援機工士、召喚師與黑魔法師。戰鬥中 10 秒未施放共用冷卻技能（GCD）時，會對目前目標嘗試施放一次可用的攻擊技能，以恢復自動循環。");
        ImGui.TextWrapped("FSD 在首領樓層（含正統優雷卡、朝聖交錯路 99 層）等待 30 秒仍未開戰時，會對最近可攻擊的敵人嘗試施放技能。只使用無位移的單體技能，並優先選擇瞬發技能。");
        ImGui.Spacing();
        if (ImGui.Button(monitoringEnabled ? "停止監測" : "啟動監測"))
            monitoringEnabled = !monitoringEnabled;

        ImGui.SameLine();
        ImGui.BeginDisabled(pendingCast.HasValue || testRequested);
        if (ImGui.Button("測試技能"))
            testRequested = true;
        ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.TextUnformatted($"狀態  {monitorStatus}");
        if (timer.IsRunning)
        {
            var remaining = timer.RemainingMilliseconds(Environment.TickCount64);
            ImGui.TextUnformatted(remaining > 0
                ? $"距自動嘗試  {Math.Ceiling(remaining / 1000d):0} 秒"
                : "已達到 10 秒閾值");
        }

        ImGui.TextWrapped(castStatus);
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextUnformatted($"外掛成功施放  {castsConfirmed} 次");

        if (history.Count == 0)
        {
            ImGui.TextDisabled("尚無施放紀錄");
            return;
        }

        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp;
        if (!ImGui.BeginTable("CastHistory", 3, flags, new Vector2(0, Math.Max(80, ImGui.GetContentRegionAvail().Y))))
            return;

        try
        {
            ImGui.TableSetupColumn("時間");
            ImGui.TableSetupColumn("技能");
            ImGui.TableSetupColumn("來源");
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();

            for (var index = history.Count - 1; index >= 0; index--)
            {
                var entry = history[index];
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted(entry.Time.ToString("MM-dd HH:mm:ss"));
                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted(SkillName(entry.ActionId));
                ImGui.TableSetColumnIndex(2);
                ImGui.TextUnformatted(entry.IsTest ? "測試" : "自動");
            }
        }
        finally
        {
            ImGui.EndTable();
        }
    }
}
