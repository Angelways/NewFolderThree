using System.Net.Http;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Runtime;
using Gameplay.Dalamud.World;
using NewFolderThree.UI;

namespace NewFolderThree;

internal sealed class FsdWindow : Window
{
    private const string BeginnerGuideUrl = "https://github.com/Angelways/DalamudPlugins/blob/main/Docx/NewFolderThree%E4%BD%BF%E7%94%A8%E6%95%99%E7%A8%8B.md";

    private static readonly string[] MainTabLabels =
    [
        "⚔ FSD",
        "◈ 樓層探索圖",
        "✦ 內建循環",
        "» 深宮移速",
        "▣ 可續存檔",
        "? 說明",
    ];

    private static readonly string[] RotationJobLabels =
    [
        "機工士（死宮／天宮）",
        "黑魔法師（正統／朝聖）",
    ];

    // Strict chronological order: 死者宮殿 → 天之御柱 → 正統優雷卡 → 朝聖交錯路
    private static readonly (uint DungeonId, string Label, string ShortLabel)[] SpeedDungeons =
    [
        (1u, "死者宮殿", "死宮"),
        (2u, "天之御柱", "天宮"),
        (3u, "正統優雷卡", "正統優雷卡"),
        (4u, "朝聖交錯路", "朝聖"),
    ];

    private static readonly string[] SpeedDungeonLabels =
    [
        "死者宮殿",
        "天之御柱",
        "正統優雷卡",
        "朝聖交錯路",
    ];

    private readonly FsdApplication _application;
    private readonly YAxisAdjustController _yAxis;
    private readonly DeepDungeonMachinistRotation _machinistRotation;
    private readonly DeepDungeonBlackMageRotation _blackMageRotation;
    private readonly AutoFoodController _autoFood;
    private readonly ReconnectController _reconnect;
    private readonly Configuration _configuration;
    private readonly DeepDungeonSpeedController _potdSpeed;
    private readonly DeepDungeonMovementController _movement;
    private readonly PixelFonts _fonts;
    private readonly PixelTheme _theme;
    private readonly string _hostVersion;
    private readonly Action _onSwitchToCompact;

    private IDisposable? _activeFontScope;
    private PixelTheme.StyleScope? _activeStyleScope;

    private int _activeMainTab;
    private int _activeRotationTab;
    private int _activeSpeedTab;

    private volatile bool _communityConnected;
    private int _probeInFlight;
    private long _nextProbeTick;
    private string? _tutorialOpenError;

    public FsdWindow(
        FsdApplication application,
        YAxisAdjustController yAxis,
        DeepDungeonMachinistRotation machinistRotation,
        DeepDungeonBlackMageRotation blackMageRotation,
        AutoFoodController autoFood,
        ReconnectController reconnect,
        Configuration configuration,
        DeepDungeonSpeedController potdSpeed,
        DeepDungeonMovementController movement,
        PixelFonts fonts,
        PixelTheme theme,
        string hostVersion,
        Action onSwitchToCompact)
        : base($"NewFolderThree###{ProductIdentity.InternalName}", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _yAxis = yAxis ?? throw new ArgumentNullException(nameof(yAxis));
        _machinistRotation = machinistRotation ?? throw new ArgumentNullException(nameof(machinistRotation));
        _blackMageRotation = blackMageRotation ?? throw new ArgumentNullException(nameof(blackMageRotation));
        _autoFood = autoFood ?? throw new ArgumentNullException(nameof(autoFood));
        _reconnect = reconnect;
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _potdSpeed = potdSpeed ?? throw new ArgumentNullException(nameof(potdSpeed));
        _movement = movement;
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _hostVersion = hostVersion;
        _onSwitchToCompact = onSwitchToCompact ?? throw new ArgumentNullException(nameof(onSwitchToCompact));

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(760f, 500f),
            MaximumSize = new Vector2(2200f, 1600f),
        };
        Size = new Vector2(920f, 690f);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void PreDraw()
    {
        _activeFontScope = _fonts.Push(PixelFontTier.Body);
        _activeStyleScope = _theme.PushStyleScope();
    }

    public override void PostDraw()
    {
        _activeStyleScope?.Dispose();
        _activeStyleScope = null;
        _activeFontScope?.Dispose();
        _activeFontScope = null;
    }

    public override void Draw()
    {
        _theme.DrawWindowChrome();

        string navLabel = VNav.ActiveProvider switch
        {
            NavProviderKind.Navex => "Navex",
            NavProviderKind.MappingTheRealm => "MappingTheRealm",
            NavProviderKind.VNavmesh => "vnavmesh",
            _ => "無",
        };

        string subtitle = BuildHeaderSubtitle();
        _theme.DrawHeader(_fonts, $"v{_hostVersion}", _application.IsRunActive, navLabel, subtitle, out bool toggleCompact, out bool closeClicked);
        if (closeClicked)
            IsOpen = false;
        if (toggleCompact)
        {
            _onSwitchToCompact();
            _theme.DrawWindowFrameOverlay();
            return;
        }

        PixelTheme.DrawPixelTabBar("##FsdPixelTabs", ref _activeMainTab, MainTabLabels);

        // Pinned global FSD action bar: visible on every tab and unaffected by page scrolling
        ImGui.BeginDisabled(_reconnect.IsPending);
        _application.DrawFsdActionBar(
            onOpenFloorMap: () => _activeMainTab = _activeMainTab == 1 ? 0 : 1,
            floorMapActive: _activeMainTab == 1);
        ImGui.EndDisabled();
        PixelTheme.DrawPixelSeparator();

        // Scrollable content body beneath pinned pixel header, tab bar & action bar
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
        if (ImGui.BeginChild("##FsdPixelContentScroll", new Vector2(0f, -4f), false))
        {
            switch (_activeMainTab)
            {
                case 0:
                    DrawFsdTab();
                    break;
                case 1:
                    DrawFloorMapTab();
                    break;
                case 2:
                    DrawBuiltInRotationTab();
                    break;
                case 3:
                    DrawPotdSpeedSettings();
                    break;
                case 4:
                    DrawSavesTab();
                    break;
                default:
                    DrawHelpTab();
                    break;
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();

        _theme.DrawWindowFrameOverlay();
    }

    private string BuildHeaderSubtitle()
    {
        var dd = _application.CurrentDeepDungeonState;
        if (dd.IsValid && dd.Floor > 0)
        {
            string dungeonName = dd.DungeonId switch
            {
                1u => "死者宮殿",
                2u => "天之御柱",
                3u => "正統優雷卡",
                4u => "朝聖交錯路",
                _ => "深層迷宮",
            };
            return $"{dungeonName} · F{dd.Floor}";
        }
        var (selDungeon, selMode) = _application.GetSelectedDungeonSummary();
        return $"{selDungeon} · {selMode}";
    }

    private void DrawFsdTab()
    {
        if (_reconnect.Status is { } status || _reconnect.IsPending)
        {
            if (PixelTheme.BeginPixelCard("##reconnectCard", _fonts, "重連狀態"))
            {
                if (_reconnect.Status is { } reconnectStatus)
                    ImGui.TextWrapped(reconnectStatus);
                if (_reconnect.IsPending && PixelTheme.DrawPixelButton("##cancelReconnect", "■ 取消重連並停止 FSD", PixelButtonVariant.Stop))
                    _reconnect.Cancel();
            }
            PixelTheme.EndPixelCard();
        }

        bool reconnecting = _reconnect.IsPending;
        ImGui.BeginDisabled(reconnecting);

        // V3 Balanced 2-Column Split (Left 7/12: Dungeon/Mode/FSD Options | Right 5/12: Complete General Assistant)
        if (ImGui.BeginTable("##fsdV3TwoCol", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("##fsdLeftCol", ImGuiTableColumnFlags.WidthStretch, 0.58f);
            ImGui.TableSetupColumn("##fsdRightCol", ImGuiTableColumnFlags.WidthStretch, 0.42f);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            if (PixelTheme.BeginPixelCard("##fsdControlCard", _fonts, "深宮主控與攻略模式"))
            {
                _application.DrawFsdControlColumn();
            }
            PixelTheme.EndPixelCard();

            ImGui.TableSetColumnIndex(1);
            if (PixelTheme.BeginPixelCard("##fsdGeneralAssistCard", _fonts, "通用輔助"))
            {
                _application.DrawGeneralAssistantSettings();
                PixelTheme.DrawPixelSeparator();
                _autoFood.Draw();
                PixelTheme.DrawPixelSeparator();
                _yAxis.DrawSettings();
            }
            PixelTheme.EndPixelCard();

            ImGui.EndTable();
        }

        ImGui.EndDisabled();
    }

    private void DrawFloorMapTab()
    {
        if (PixelTheme.BeginPixelCard("##floorExplorationCard", _fonts))
        {
            _application.DrawFloorExplorationTab();
        }
        PixelTheme.EndPixelCard();
    }

    private void DrawBuiltInRotationTab()
    {
        PixelTheme.DrawPixelTabBar("##builtInRotationPixelTabs", ref _activeRotationTab, RotationJobLabels, compact: true);

        if (PixelTheme.BeginPixelCard("##rotationDetailCard", _fonts, _activeRotationTab == 0 ? "機工士內建循環" : "黑魔法師內建循環"))
        {
            if (_activeRotationTab == 0)
                _machinistRotation.Draw();
            else
                _blackMageRotation.Draw();

            PixelTheme.DrawPixelSeparator();
            using (_fonts.Push(PixelFontTier.Small))
            {
                ImGui.PushStyleColor(ImGuiCol.Text, PixelTheme.TextMuted);
                ImGui.TextWrapped("內建守護：FSD 運行期間預設啟用戰鬥循環卡頓自動恢復（戰鬥中 10 秒未施放 GCD 或首領層 30 秒未開戰時自動嘗試恢復輸出）。");
                ImGui.PopStyleColor();
            }
        }
        PixelTheme.EndPixelCard();
    }

    private void DrawPotdSpeedSettings()
    {
        PixelTheme.DrawPixelTabBar("##speedDungeonPixelTabs", ref _activeSpeedTab, SpeedDungeonLabels, compact: true);
        if (_activeSpeedTab < 0 || _activeSpeedTab >= SpeedDungeons.Length)
            _activeSpeedTab = 0;

        var (dungeonId, label, _) = SpeedDungeons[_activeSpeedTab];
        if (PixelTheme.BeginPixelCard("##speedConfigCard", _fonts, $"{label} · 移速設定"))
        {
            var profile = _configuration.GetSpeedProfile(dungeonId);
            bool enabled = profile.Enabled;
            bool changed = ImGui.Checkbox($"啟用移速調整##speedEn_{dungeonId}", ref enabled);

            float addition = profile.SpeedAddition;
            ImGui.SetNextItemWidth(280f);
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

            PixelTheme.DrawPixelSeparator();

            var summary = string.Join(" | ", SpeedDungeons.Select(d =>
            {
                var p = _configuration.GetSpeedProfile(d.DungeonId);
                return $"{d.ShortLabel}：{(p.Enabled ? $"+{p.SpeedAddition:F2}{(p.MaxAcceleration ? "/急加速" : "")}" : "關")}";
            }));
            using (_fonts.Push(PixelFontTier.Small))
            {
                ImGui.TextColored(PixelTheme.GoldMain, $"各深宮獨立配置：{summary}");
                ImGui.Spacing();
                ImGui.PushStyleColor(ImGuiCol.Text, PixelTheme.TextMuted);
                ImGui.TextWrapped("本移速調整適用於全部四個深層迷宮且各自獨立儲存配置：死者宮殿於非首領層與 200 層生效，天之御柱於非首領層（整十層除外）生效；正統優雷卡與朝聖交錯路於所有樓層（含首領層）均生效。");
                ImGui.TextWrapped("同時，本插件會在特定的層數阻止某些危險技能的釋放。");
                ImGui.PopStyleColor();
            }

            if (_potdSpeed.Status is { Length: > 0 } status)
            {
                PixelTheme.DrawPixelSeparator();
                ImGui.TextWrapped(status);
            }
        }
        PixelTheme.EndPixelCard();

        if (PixelTheme.BeginPixelCard("##movementSafetyCard", _fonts, "移動輔助與防擊退"))
        {
            bool preventKnockback = _configuration.PtKnockbackPreventionEnabled;
            bool forceMove = _configuration.DeepDungeonForceMoveEnabled;
            bool movementChanged = ImGui.Checkbox("防擊退（妖宮 71–99 層）", ref preventKnockback);
            if (!_movement.KnockbackAvailable)
                ImGui.TextColored(PixelTheme.TextMuted, "防擊退目前無法使用。");
            movementChanged |= ImGui.Checkbox("強制移動（正統優雷卡除外）", ref forceMove);
            if (!_movement.ForceMoveAvailable)
                ImGui.TextColored(PixelTheme.TextMuted, "強制移動目前無法使用。");
            if (movementChanged)
            {
                _configuration.PtKnockbackPreventionEnabled = preventKnockback;
                _configuration.DeepDungeonForceMoveEnabled = forceMove;
                _configuration.SavePluginConfig();
            }
        }
        PixelTheme.EndPixelCard();
    }

    private void DrawSavesTab()
    {
        if (PixelTheme.BeginPixelCard("##progressionSavesCard", _fonts, "目前可以自動繼續的存檔"))
        {
            _application.DrawProgressionSaves();
        }
        PixelTheme.EndPixelCard();
    }

    private void DrawHelpTab()
    {
        if (PixelTheme.BeginPixelCard("##helpGuideCard", _fonts, "新手教程與使用須知"))
        {
            DrawTutorialButton();
            PixelTheme.DrawPixelSeparator();
            _application.DrawCompanionSettings();
            PixelTheme.DrawPixelSeparator();
            DrawHelpBullet("前置插件：Navex／MappingTheRealm／vnavmesh 任一導航插件。");
            DrawHelpBullet("本插件已內建了機工士（適用於死者宮殿與天之御柱）與黑魔法師（適用於正統優雷卡與朝聖交錯路）自動循環，無需啟用其他自動循環插件。");
            DrawHelpBullet("請關閉其他插件的任何目標選擇、移速修改、自動躲避等功能（如 Bossmod Reborn）。");
            DrawHelpBullet("死靈術士需要強強 PC，請勿限制低幀。", PixelTheme.GoldMain);
        }
        PixelTheme.EndPixelCard();

        if (PixelTheme.BeginPixelCard("##helpTelemetryCard", _fonts, "社群共創詳細地圖服務"))
        {
            DrawTelemetryDisclosure();
        }
        PixelTheme.EndPixelCard();
    }

    private static void DrawHelpBullet(string text, Vector4? color = null)
    {
        if (color.HasValue)
            ImGui.PushStyleColor(ImGuiCol.Text, color.Value);
        ImGui.TextUnformatted("•");
        ImGui.SameLine(0f, 6f);
        ImGui.BeginGroup();
        ImGui.TextWrapped(text);
        ImGui.EndGroup();
        if (color.HasValue)
            ImGui.PopStyleColor();
    }

    private void DrawTutorialButton()
    {
        if (PixelTheme.DrawPixelButton("##openTutorialBtn", "▶ 打開新手教程 ↗", PixelButtonVariant.Amber))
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
        bool telemetryEnabled = _configuration.CommunityTelemetryEnabled;
        if (ImGui.Checkbox("啟用社群共創詳細地圖服務", ref telemetryEnabled))
        {
            _configuration.CommunityTelemetryEnabled = telemetryEnabled;
            if (!telemetryEnabled)
            {
                _communityConnected = false;
                _nextProbeTick = 0;
                _configuration.SavePluginConfig();
            }
            else
            {
                _nextProbeTick = 0;
                _configuration.SavePluginConfig();
            }
        }
        ImGui.SameLine();
        ImGui.TextColored(PixelTheme.GoldMain, "(?)");
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28f);
            ImGui.TextUnformatted("啟用時將以隨機匿名識別碼上傳不含角色、帳號或伺服器資訊的正統優雷卡（EO）深宮地圖證據；朝聖交錯路（PT）詳細地圖已封板內建，不受此開關影響。");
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

        ImGui.Spacing();
        if (_communityConnected)
            PixelTheme.DrawInlineBadge("● 已連接", PixelTheme.RunBadgeBg, PixelTheme.EmeraldTop, PixelTheme.RunBadgeText);
        else
            PixelTheme.DrawInlineBadge("○ 未連接", PixelTheme.StoneBg, PixelTheme.StoneTop, PixelTheme.TextMuted);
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
