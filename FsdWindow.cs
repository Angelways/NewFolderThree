using System.Net.Http;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using DeepDungeon.Fsd.Dalamud;

namespace NewFolderThree;

internal sealed class FsdWindow : Window
{
    private const string BeginnerGuideUrl = "https://github.com/Angelways/DalamudPlugins/blob/main/Docx/NewFolderThree%E4%BD%BF%E7%94%A8%E6%95%99%E7%A8%8B.md";

    private readonly FsdApplication _application;
    private readonly YAxisAdjustController _yAxis;
    private readonly CombatRecovery _combatRecovery;
    private readonly DeepDungeonMachinistRotation _machinistRotation;
    private readonly AutoFoodController _autoFood;
    private readonly ReconnectController _reconnect;
    private readonly Configuration _configuration;
    private readonly DeepDungeonSpeedController _potdSpeed;
    private readonly DeepDungeonMovementController _movement;
    private volatile bool _communityConnected;
    private int _probeInFlight;
    private long _nextProbeTick;
    private string? _tutorialOpenError;

    public FsdWindow(FsdApplication application, YAxisAdjustController yAxis,
        CombatRecovery combatRecovery, DeepDungeonMachinistRotation machinistRotation,
        AutoFoodController autoFood, ReconnectController reconnect,
        Configuration configuration, DeepDungeonSpeedController potdSpeed, DeepDungeonMovementController movement)
        : base($"你是壞孩子###{ProductIdentity.InternalName}")
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _yAxis = yAxis ?? throw new ArgumentNullException(nameof(yAxis));
        _combatRecovery = combatRecovery;
        _machinistRotation = machinistRotation ?? throw new ArgumentNullException(nameof(machinistRotation));
        _autoFood = autoFood ?? throw new ArgumentNullException(nameof(autoFood));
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
            DrawTutorialButton();
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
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
            _autoFood.Draw();
            _yAxis.DrawSettings();
            ImGui.EndDisabled();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("深宮移速"))
        {
            DrawPotdSpeedSettings();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("內建機工循環"))
        {
            _machinistRotation.Draw();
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
        ImGui.TextWrapped("本移速調整適用於全部四個深層迷宮且各自獨立儲存配置：死者宮殿於非首領層與 200 層生效，天之御柱於非首領層（整十層除外）生效；正統優雷卡與朝聖交錯路於所有樓層（含首領層）均生效。");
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
        movementChanged |= ImGui.Checkbox("強制移動（正統優雷卡除外）", ref forceMove);
        if (!_movement.ForceMoveAvailable)
            ImGui.TextUnformatted("強制移動目前無法使用。");
        if (movementChanged)
        {
            _configuration.PtKnockbackPreventionEnabled = preventKnockback;
            _configuration.DeepDungeonForceMoveEnabled = forceMove;
            _configuration.SavePluginConfig();
        }
    }

    private void DrawTutorialButton()
    {
        if (ImGui.Button("打開新手教程"))
        {
            try
            {
                Util.OpenLink(BeginnerGuideUrl);
                _tutorialOpenError = null;
            }
            catch (Exception)
            {
                _tutorialOpenError = $"無法自動打開瀏覽器，請手動前往：{BeginnerGuideUrl}";
            }
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("在瀏覽器中打開線上新手教程");
        if (!string.IsNullOrEmpty(_tutorialOpenError))
        {
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), _tutorialOpenError);
        }
    }

    private void DrawTelemetryDisclosure()
    {
        ImGui.Text("社群共創詳細地圖服務");
        bool telemetryEnabled = _configuration.CommunityTelemetryEnabled;
        if (ImGui.Checkbox("啟用社群共創詳細地圖服務", ref telemetryEnabled))
        {
            _configuration.CommunityTelemetryEnabled = telemetryEnabled;
            if (!telemetryEnabled)
            {
                _communityConnected = false;
                _nextProbeTick = 0;
                if (_configuration.Fsd.UseDetailedMap)
                {
                    _configuration.Fsd.UseDetailedMap = false;
                    _configuration.Save(_configuration.Fsd);
                }
                else
                {
                    _configuration.SavePluginConfig();
                }
            }
            else
            {
                _nextProbeTick = 0;
                _configuration.SavePluginConfig();
            }
        }
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28f);
            ImGui.TextUnformatted("啟用時將以隨機匿名識別碼上傳不含角色、帳號或伺服器資訊的深宮地圖證據；取消勾選即立即停用並同時關閉「使用詳細地圖」。");
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
        ImGui.TextWrapped("深宮地圖與寶藏存在某種規律，加入社群共創開啟完善詳細地圖服務。");

        var capabilities = NewFolder3BuildProfile.Capabilities;
        bool hasEndpoint = capabilities.HasOnlineCatalogService ||
            capabilities.HasCommunityEvidenceUpload ||
            capabilities.HasUsageTelemetry ||
            capabilities.HasLongRunLogUpload;
        if (telemetryEnabled && hasEndpoint)
            TriggerCommunityHealthProbe(capabilities);
        else
            _communityConnected = false;

        ImGui.TextUnformatted("狀態：");
        ImGui.SameLine(0f, 0f);
        if (_communityConnected)
            ImGui.TextColored(new Vector4(0.35f, 0.85f, 0.55f, 1f), "已連接");
        else
            ImGui.TextDisabled("未連接");
    }

    private void TriggerCommunityHealthProbe(NewFolder3BuildCapabilities capabilities)
    {
        long now = Environment.TickCount64;
        if (now < Volatile.Read(ref _nextProbeTick))
            return;
        if (Interlocked.CompareExchange(ref _probeInFlight, 1, 0) != 0)
            return;

        Uri? baseUri = capabilities.DetailedMapCatalogEndpoint ?? capabilities.CommunityEvidenceEndpoint;
        if (baseUri == null)
        {
            Volatile.Write(ref _probeInFlight, 0);
            _communityConnected = false;
            return;
        }
        var healthUri = new Uri(baseUri, "/healthz");
        string? pin = capabilities.ServerCertificateSha256;
        Volatile.Write(ref _nextProbeTick, now + 60_000);

        _ = Task.Run(async () =>
        {
            bool ok = false;
            try
            {
                HttpMessageHandler? handler = DetailedMapHostOptions.CreatePinnedHttpMessageHandler(pin);
                using var client = handler == null
                    ? new HttpClient()
                    : new HttpClient(handler, disposeHandler: true);
                client.Timeout = TimeSpan.FromSeconds(3);
                using HttpResponseMessage resp = await client.GetAsync(healthUri).ConfigureAwait(false);
                ok = resp.IsSuccessStatusCode;
            }
            catch
            {
                ok = false;
            }
            finally
            {
                _communityConnected = ok;
                if (!ok)
                    Volatile.Write(ref _nextProbeTick, Environment.TickCount64 + 15_000);
                Volatile.Write(ref _probeInFlight, 0);
            }
        });
    }

}
