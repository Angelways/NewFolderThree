using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DeepDungeon.Fsd.Dalamud;
using Gameplay.Dalamud.World;
using NewFolderThree.UI;

namespace NewFolderThree;

/// <summary>
/// Independent Compact Mode HUD window with its own ImGui window ID so position and size
/// are persisted separately from the full 6-tab <see cref="FsdWindow"/>.
/// </summary>
internal sealed class FsdCompactWindow : Window
{
    private readonly FsdApplication _application;
    private readonly AutoFoodController _autoFood;
    private readonly ReconnectController _reconnect;
    private readonly Configuration _configuration;
    private readonly PixelFonts _fonts;
    private readonly PixelTheme _theme;
    private readonly Action _onSwitchToFull;

    private IDisposable? _activeFontScope;
    private PixelTheme.StyleScope? _activeStyleScope;

    private Vector2? _pendingResize;
    private bool _clearSizeNextFrame;
    private bool _autoFitHeightPending;
    private bool _lastMiniMapExpanded;

    public FsdCompactWindow(
        FsdApplication application,
        AutoFoodController autoFood,
        ReconnectController reconnect,
        Configuration configuration,
        PixelFonts fonts,
        PixelTheme theme,
        Action onSwitchToFull)
        : base($"NewFolderThree Compact###{ProductIdentity.InternalName}_Compact", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _autoFood = autoFood ?? throw new ArgumentNullException(nameof(autoFood));
        _reconnect = reconnect ?? throw new ArgumentNullException(nameof(reconnect));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _onSwitchToFull = onSwitchToFull ?? throw new ArgumentNullException(nameof(onSwitchToFull));

        _lastMiniMapExpanded = _configuration.CompactMiniMapExpanded;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(356f, 220f),
            MaximumSize = new Vector2(520f, 760f),
        };

        float initialH = _configuration.CompactMiniMapExpanded
            ? (_configuration.CompactHeightExpanded ?? 585f)
            : (_configuration.CompactHeightCollapsed ?? 392f);
        Size = new Vector2(380f, initialH);
        SizeCondition = ImGuiCond.FirstUseEver;

        // Only auto-fit on initial open if the user has never customized this state's height yet
        _autoFitHeightPending = _configuration.CompactMiniMapExpanded
            ? _configuration.CompactHeightExpanded is null
            : _configuration.CompactHeightCollapsed is null;
    }

    public override void PreDraw()
    {
        bool miniMapExpanded = _configuration.CompactMiniMapExpanded;
        if (miniMapExpanded != _lastMiniMapExpanded)
        {
            _lastMiniMapExpanded = miniMapExpanded;
            QueueMiniMapHeightTransition(miniMapExpanded, currentWidth: null);
        }

        if (_pendingResize is { } targetSize)
        {
            Size = targetSize;
            SizeCondition = ImGuiCond.Always;
            _pendingResize = null;
            _clearSizeNextFrame = true;
        }
        else if (_clearSizeNextFrame)
        {
            Size = null;
            SizeCondition = ImGuiCond.FirstUseEver;
            _clearSizeNextFrame = false;
        }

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

        var curSize = ImGui.GetWindowSize();
        string navLabel = VNav.ActiveProvider switch
        {
            NavProviderKind.Navex => "Navex",
            NavProviderKind.MappingTheRealm => "MappingTheRealm",
            NavProviderKind.VNavmesh => "vnavmesh",
            _ => "無",
        };

        var snap = _application.GetCompactUiSnapshot();
        _theme.DrawCompactHeader(_fonts, snap.FsdActive, out bool expandClicked, out bool closeClicked);
        if (closeClicked)
        {
            PersistCurrentStateHeight(curSize.Y);
            IsOpen = false;
        }
        if (expandClicked)
        {
            PersistCurrentStateHeight(curSize.Y);
            _onSwitchToFull();
            _theme.DrawWindowFrameOverlay();
            return;
        }

        float headerBottomY = ImGui.GetCursorPosY();
        float childContentH = 0f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
        if (ImGui.BeginChild("##FsdCompactScroll", new Vector2(0f, -4f), false))
        {
            if (_reconnect.Status is { } || _reconnect.IsPending)
            {
                if (PixelTheme.BeginPixelCard("##compactReconnect", _fonts, "重連狀態"))
                {
                    if (_reconnect.Status is { } reconnectStatus)
                        ImGui.TextWrapped(reconnectStatus);
                    if (_reconnect.IsPending && PixelTheme.DrawPixelButton("##compactCancelReconnect", "■ 取消重連", PixelButtonVariant.Stop))
                        _reconnect.Cancel();
                }
                PixelTheme.EndPixelCard();
            }

            // Card 1: Target, Floor, Nav & Live Status
            if (PixelTheme.BeginPixelCard("##compactTargetCard", _fonts))
            {
                string titleText = snap.InDeepDungeon && snap.CurrentFloor > 0
                    ? $"{snap.DungeonName} · F{snap.CurrentFloor}"
                    : $"{snap.DungeonName} · 本外待機";

                var dl = ImGui.GetWindowDrawList();
                var rowStart = PixelTheme.Snap(ImGui.GetCursorScreenPos());
                float availW = MathF.Round(ImGui.GetContentRegionAvail().X);
                using (_fonts.Push(PixelFontTier.Small))
                {
                    var navSz = PixelTheme.MeasureBadge(navLabel);
                    var navMin = PixelTheme.Snap(new Vector2(rowStart.X + availW - navSz.X, rowStart.Y));
                    PixelTheme.DrawBadgeAt(dl, navMin, navLabel, PixelTheme.NavPillBg, PixelTheme.NavPillBevel, PixelTheme.NavPillText);

                    dl.PushClipRect(rowStart, new Vector2(navMin.X - 6f, rowStart.Y + navSz.Y + 2f), true);
                    dl.AddText(
                        PixelTheme.Snap(new Vector2(rowStart.X, rowStart.Y + (navSz.Y - ImGui.GetTextLineHeight()) * 0.5f)),
                        PixelTheme.U32(PixelTheme.GoldBright),
                        titleText);
                    dl.PopClipRect();
                    ImGui.Dummy(new Vector2(availW, navSz.Y));

                    // Mode & Loop Summary
                    var modeRow = PixelTheme.Snap(ImGui.GetCursorScreenPos());
                    var loopSz = ImGui.CalcTextSize(snap.LoopSummary);
                    float lineH = ImGui.GetTextLineHeight();
                    dl.AddText(new Vector2(MathF.Round(modeRow.X + availW - loopSz.X), modeRow.Y), PixelTheme.U32(PixelTheme.GoldMain), snap.LoopSummary);
                    dl.PushClipRect(modeRow, new Vector2(modeRow.X + availW - loopSz.X - 6f, modeRow.Y + lineH + 2f), true);
                    dl.AddText(modeRow, PixelTheme.U32(PixelTheme.TextMuted), snap.ModeName);
                    dl.PopClipRect();
                    ImGui.Dummy(new Vector2(availW, lineH));

                    // Status Line
                    ImGui.PushStyleColor(ImGuiCol.Text, snap.FsdActive ? PixelTheme.RunBadgeText : PixelTheme.TextMuted);
                    ImGui.TextWrapped(snap.StatusLine);
                    ImGui.PopStyleColor();
                }
            }
            PixelTheme.EndPixelCard();

            // Action Controls (Start / Stop / Pause after set)
            ImGui.BeginDisabled(_reconnect.IsPending);
            _application.DrawCompactActionControls();
            ImGui.EndDisabled();
            ImGui.Spacing();

            // Card 2: Full Food & Recovery Potion Telemetry
            if (PixelTheme.BeginPixelCard("##compactTelemetryCard", _fonts))
            {
                string foodSummary = _autoFood.GetCompactSummary();
                var foodCol = foodSummary == "未啟用" ? PixelTheme.TextMuted : PixelTheme.TextPrimary;
                PixelTheme.DrawCompactMetricRow(_fonts, "自動食物", foodSummary, foodCol);
                ImGui.Spacing();

                string countPart = snap.RecoveryPotionCount is int c ? $"x{c}" : "-";
                string potSummary = snap.AutoRecoveryPotionEnabled
                    ? $"{snap.RecoveryPotionName} {snap.RecoveryPotionThreshold}% · {countPart}"
                    : $"{snap.RecoveryPotionName} 關閉 · {countPart}";
                var potCol = snap.RecoveryPotionCount is int low && low < 20
                    ? new Vector4(1f, 0.50f, 0.50f, 1f)
                    : (snap.AutoRecoveryPotionEnabled ? PixelTheme.GoldBright : PixelTheme.TextMuted);
                PixelTheme.DrawCompactMetricRow(_fonts, "恢復藥劑", potSummary, potCol);
            }
            PixelTheme.EndPixelCard();

            // Bottom Collapsible Mini Floor Exploration Map Drawer
            bool mapExpanded = _configuration.CompactMiniMapExpanded;
            string mapBtnLabel = mapExpanded
                ? "◈ 迷你樓層探索圖   ▾ 收起###compact_map_toggle"
                : "◈ 迷你樓層探索圖   ▸ 展開###compact_map_toggle";
            float mapBtnW = MathF.Max(200f, ImGui.GetContentRegionAvail().X);
            ImGui.PushStyleColor(ImGuiCol.Text, PixelTheme.GoldBright);
            if (ImGui.Button(mapBtnLabel, new Vector2(mapBtnW, MathF.Round(ImGui.GetFrameHeight() + 2f))))
            {
                PersistCurrentStateHeight(curSize.Y, saveNow: false);
                mapExpanded = !mapExpanded;
                _configuration.CompactMiniMapExpanded = mapExpanded;
                _configuration.SavePluginConfig();
                _lastMiniMapExpanded = mapExpanded;
                QueueMiniMapHeightTransition(mapExpanded, curSize.X);
            }
            ImGui.PopStyleColor();

            if (mapExpanded)
            {
                ImGui.Spacing();
                if (PixelTheme.BeginPixelCard("##compactMiniMapCard", _fonts))
                {
                    _application.DrawCompactMiniMap();
                }
                PixelTheme.EndPixelCard();
            }

            childContentH = ImGui.GetCursorPosY();
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();

        if (_autoFitHeightPending && childContentH > 0f && _pendingResize is null)
        {
            float neededH = Math.Clamp(MathF.Ceiling(headerBottomY + childContentH + ImGui.GetStyle().WindowPadding.Y + 8f), 220f, 760f);
            if (MathF.Abs(neededH - curSize.Y) > 4f)
                _pendingResize = new Vector2(Math.Clamp(curSize.X, 356f, 520f), neededH);
            _autoFitHeightPending = false;
        }

        _theme.DrawWindowFrameOverlay();
    }

    private void QueueMiniMapHeightTransition(bool targetExpanded, float? currentWidth)
    {
        float? savedH = targetExpanded ? _configuration.CompactHeightExpanded : _configuration.CompactHeightCollapsed;
        float w = currentWidth is >= 356f and <= 520f ? currentWidth.Value : 380f;
        if (savedH is >= 220f and <= 760f)
        {
            _pendingResize = new Vector2(w, savedH.Value);
            _autoFitHeightPending = false;
        }
        else
        {
            _pendingResize = new Vector2(w, targetExpanded ? 585f : 392f);
            _autoFitHeightPending = true;
        }
    }

    private void PersistCurrentStateHeight(float currentH, bool saveNow = true)
    {
        if (_clearSizeNextFrame || _pendingResize is not null || currentH < 220f || currentH > 760f)
            return;

        bool changed = false;
        if (_configuration.CompactMiniMapExpanded)
        {
            if (_configuration.CompactHeightExpanded is null || MathF.Abs(_configuration.CompactHeightExpanded.Value - currentH) > 2f)
            {
                _configuration.CompactHeightExpanded = MathF.Round(currentH);
                changed = true;
            }
        }
        else
        {
            if (_configuration.CompactHeightCollapsed is null || MathF.Abs(_configuration.CompactHeightCollapsed.Value - currentH) > 2f)
            {
                _configuration.CompactHeightCollapsed = MathF.Round(currentH);
                changed = true;
            }
        }

        if (changed && saveNow)
            _configuration.SavePluginConfig();
    }
}
