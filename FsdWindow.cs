using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using DeepDungeon.Fsd.Dalamud;

namespace NewFolderThree;

internal sealed class FsdWindow : Window
{
    private readonly FsdApplication _application;
    private readonly YAxisAdjustController _yAxis;
    private readonly CombatRecovery _combatRecovery;
    private readonly ReconnectController _reconnect;
    private readonly Configuration _configuration;
    private readonly DeepDungeonSpeedController _potdSpeed;
    private readonly DeepDungeonMovementController _movement;

    public FsdWindow(FsdApplication application, YAxisAdjustController yAxis,
        CombatRecovery combatRecovery, ReconnectController reconnect,
        Configuration configuration, DeepDungeonSpeedController potdSpeed, DeepDungeonMovementController movement)
        : base($"你是壞孩子###{ProductIdentity.InternalName}")
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _yAxis = yAxis ?? throw new ArgumentNullException(nameof(yAxis));
        _combatRecovery = combatRecovery;
        _reconnect = reconnect;
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _potdSpeed = potdSpeed ?? throw new ArgumentNullException(nameof(potdSpeed));
        _movement = movement;
    }

    public override void Draw()
    {
        if (!ImGui.BeginTabBar("##FsdHostTabs"))
            return;

        if (ImGui.BeginTabItem("說明"))
        {
            _application.DrawCompanionSettings();
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.TextWrapped("它也許可以幫助你挖到一些寶藏並成為死靈術士.");
            ImGui.TextWrapped("請啟用輸出外掛的非戰鬥時對選中目標主動攻擊.");
            ImGui.TextWrapped("非妖宮建議關閉輸出插件的 AoE 避免引到輕鬆置你於死地的怪.");
            ImGui.TextWrapped("請關閉任意其他外掛的");
            ImGui.BulletText("目標選擇.");
            ImGui.BulletText("攻擊未選中的目標.");
            ImGui.BulletText("移動速度修正.");
            ImGui.BulletText("自動躲避, 如 Bossmod Reborn.");
            ImGui.Spacing();
            ImGui.TextWrapped("死靈術士需要強強 PC, 請勿制限低幀.");
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            DrawTelemetryDisclosure();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("FSD"))
        {
            if (_reconnect.Status is { } status)
                ImGui.TextWrapped(status);
            if (_reconnect.IsPending && ImGui.Button("取消重連並停止 FSD"))
                _reconnect.Cancel();
            bool reconnecting = _reconnect.IsPending;
            ImGui.BeginDisabled(reconnecting);
            _application.DrawDeepDungeonFormalPanel();
            ImGui.Separator();
            ImGui.Text("通用輔助");
            _application.DrawGeneralAssistantSettings();
            _yAxis.DrawSettings();
            ImGui.EndDisabled();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("深宮移速"))
        {
            DrawPotdSpeedSettings();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("自動嘗試恢復戰鬥循環"))
        {
            _combatRecovery.Draw();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("目前可以自動繼續的存檔"))
        {
            _application.DrawProgressionSaves();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private static readonly (uint DungeonId, string Label, string ShortLabel)[] SpeedDungeons =
    [
        (4u, "朝聖交錯路", "朝聖"),
        (1u, "死者宮殿", "死宮"),
        (2u, "天之御柱", "天宮"),
        (3u, "正統優雷卡", "正統優雷卡")
    ];

    private void DrawPotdSpeedSettings()
    {
        if (ImGui.BeginTabBar("##deepDungeonSpeedTabs"))
        {
            foreach (var (dungeonId, label, _) in SpeedDungeons)
            {
                if (!ImGui.BeginTabItem($"{label}##speedTab_{dungeonId}"))
                    continue;

                var profile = _configuration.GetSpeedProfile(dungeonId);
                bool enabled = profile.Enabled;
                bool changed = ImGui.Checkbox($"啟用移速調整##speedEn_{dungeonId}", ref enabled);

                float addition = profile.SpeedAddition;
                changed |= ImGui.SliderFloat($"移速倍率增量##speedAdd_{dungeonId}", ref addition, 0f, 5f, "%.2f");

                bool maxAcceleration = profile.MaxAcceleration;
                changed |= ImGui.Checkbox($"最大加速度##speedAcc_{dungeonId}", ref maxAcceleration);

                if (changed)
                {
                    profile.Enabled = enabled;
                    profile.SpeedAddition = float.IsFinite(addition)
                        ? Math.Clamp(addition, 0f, 5f)
                        : 0f;
                    profile.MaxAcceleration = maxAcceleration;
                    _configuration.SavePluginConfig();
                }

                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }

        var summary = string.Join(" | ", SpeedDungeons.Select(d =>
        {
            var p = _configuration.GetSpeedProfile(d.DungeonId);
            return $"{d.ShortLabel}：{(p.Enabled ? $"+{p.SpeedAddition:F2}{(p.MaxAcceleration ? "/急加速" : "")}" : "關")}";
        }));
        ImGui.TextDisabled($"各深宮獨立配置：{summary}");

        ImGui.Separator();
        ImGui.TextWrapped("本移速調整適用於全部四個深層迷宮（朝聖交錯路、死者宮殿、天之御柱、正統優雷卡），各深宮獨立儲存配置；首領層（整十層，以及朝聖交錯路／正統優雷卡 99 層）自動停用。");
        ImGui.Separator();
        ImGui.TextWrapped("同時，本插件會在特定的層數阻止某些危險技能的釋放。");
        if (_potdSpeed.Status is { Length: > 0 } status)
        {
            ImGui.Separator();
            ImGui.TextWrapped(status);
        }

        ImGui.Separator();
        bool preventKnockback = _configuration.PtKnockbackPreventionEnabled;
        bool forceMove = _configuration.DeepDungeonForceMoveEnabled;
        bool movementChanged = ImGui.Checkbox("防擊退（妖宮 71–99 層）", ref preventKnockback);
        if (!_movement.KnockbackAvailable)
            ImGui.TextUnformatted("防擊退目前無法使用。");
        movementChanged |= ImGui.Checkbox("強制移動（所有深宮模式）", ref forceMove);
        if (!_movement.ForceMoveAvailable)
            ImGui.TextUnformatted("強制移動目前無法使用。");
        if (movementChanged)
        {
            _configuration.PtKnockbackPreventionEnabled = preventKnockback;
            _configuration.DeepDungeonForceMoveEnabled = forceMove;
            _configuration.SavePluginConfig();
        }
    }

    private void DrawTelemetryDisclosure()
    {
        ImGui.Text("社群共創遙測與證據上傳");
        bool telemetryEnabled = _configuration.CommunityTelemetryEnabled;
        if (ImGui.Checkbox("啟用社群共創遙測與地圖證據上傳", ref telemetryEnabled))
        {
            _configuration.CommunityTelemetryEnabled = telemetryEnabled;
            _configuration.SavePluginConfig();
        }
        var capabilities = NewFolder3BuildProfile.Capabilities;
        bool hasEndpoint = capabilities.HasCommunityEvidenceUpload ||
            capabilities.HasUsageTelemetry ||
            capabilities.HasLongRunLogUpload;
        ImGui.TextWrapped(hasEndpoint
            ? "狀態：本構建已配置社群端點；啟用時將以隨機匿名安裝識別碼上傳每日使用次數、精細地圖點位證據及長耗時／異常寶藏的脫敏回放日誌（不包含角色、帳號或伺服器資訊），取消勾選即立即停用。"
            : "狀態：目前公開構建未配置遠端上傳端點（離線模式），不會向外部伺服器傳送資料；若未來載入配置了社群端點的構建，可隨時透過上方開關停用。");
    }

}
