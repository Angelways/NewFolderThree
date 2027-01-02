using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;

namespace NewFolderThree.UI;

internal enum PixelButtonVariant
{
    Stone,
    Start,
    Stop,
    Amber,
}

/// <summary>
/// Scheme A (Version 1): Dungeon Masonry & Gilded Gold pixel-art UI renderer and ImGui style system.
/// Replaces default Dalamud ImGui chrome with crisp integer-snapped pixel borders, tiled stone masonry,
/// gilded bronze/gold trims, custom beveled buttons/tabs/cards, and the transparent NewFolderThree pixel logo.
/// </summary>
internal sealed class PixelTheme : IDisposable
{
    public const string LogoResourceName = "NewFolderThree.Resources.NewFolderThreeLogo.png";

    // Version 1 Scheme A Palette — Dungeon Masonry & Gilded Gold
    public static readonly Vector4 ShellBg        = Hex(0x1C, 0x18, 0x11, 0.98f);
    public static readonly Vector4 HeaderBg       = Hex(0x19, 0x14, 0x0E, 1.00f);
    public static readonly Vector4 TabBarBg       = Hex(0x17, 0x12, 0x0C, 1.00f);
    public static readonly Vector4 CardBg         = Hex(0x23, 0x1D, 0x14, 1.00f);
    public static readonly Vector4 InsetBg        = Hex(0x17, 0x13, 0x0D, 1.00f);
    public static readonly Vector4 MortarLine     = Hex(0x0E, 0x0B, 0x07, 0.72f);
    public static readonly Vector4 StoneStipple   = Hex(0x2F, 0x26, 0x17, 0.45f);

    public static readonly Vector4 OutlineIndigo  = Hex(0x16, 0x11, 0x1F, 1.00f);
    public static readonly Vector4 BorderDark     = Hex(0x13, 0x0F, 0x0A, 1.00f);
    public static readonly Vector4 BevelDark      = Hex(0x47, 0x39, 0x24, 1.00f);
    public static readonly Vector4 BevelLight     = Hex(0x5E, 0x4C, 0x2E, 1.00f);
    public static readonly Vector4 BronzeInner    = Hex(0x52, 0x38, 0x23, 1.00f);
    public static readonly Vector4 CopperMid      = Hex(0xC9, 0x82, 0x45, 1.00f);
    public static readonly Vector4 BronzeShadow   = Hex(0x9E, 0x57, 0x3E, 1.00f);
    public static readonly Vector4 GoldMain       = Hex(0xE8, 0xB7, 0x52, 1.00f);
    public static readonly Vector4 GoldBright     = Hex(0xFF, 0xF2, 0x8A, 1.00f);

    public static readonly Vector4 TextPrimary    = Hex(0xF4, 0xE6, 0xC3, 1.00f);
    public static readonly Vector4 TextMuted      = Hex(0xB5, 0x9D, 0x72, 1.00f);

    public static readonly Vector4 TabIdle        = Hex(0x2B, 0x23, 0x17, 1.00f);
    public static readonly Vector4 TabHover       = Hex(0x36, 0x2C, 0x1C, 1.00f);
    public static readonly Vector4 TabActive      = Hex(0x3D, 0x31, 0x1E, 1.00f);

    public static readonly Vector4 EmeraldBg      = Hex(0x26, 0x6B, 0x4E, 1.00f);
    public static readonly Vector4 EmeraldHover   = Hex(0x2F, 0x80, 0x5E, 1.00f);
    public static readonly Vector4 EmeraldTop     = Hex(0x4A, 0xC2, 0x8D, 1.00f);
    public static readonly Vector4 EmeraldBot     = Hex(0x15, 0x3E, 0x2C, 1.00f);
    public static readonly Vector4 EmeraldText    = Hex(0xEA, 0xFF, 0xF2, 1.00f);

    public static readonly Vector4 CrimsonBg      = Hex(0x8A, 0x2C, 0x2C, 1.00f);
    public static readonly Vector4 CrimsonHover   = Hex(0xA3, 0x37, 0x37, 1.00f);
    public static readonly Vector4 CrimsonTop     = Hex(0xD9, 0x5C, 0x5C, 1.00f);
    public static readonly Vector4 CrimsonBot     = Hex(0x52, 0x17, 0x17, 1.00f);
    public static readonly Vector4 CrimsonText    = Hex(0xFF, 0xEC, 0xEC, 1.00f);

    public static readonly Vector4 AmberBg        = Hex(0x8C, 0x5D, 0x1C, 1.00f);
    public static readonly Vector4 AmberHover     = Hex(0xA6, 0x70, 0x24, 1.00f);
    public static readonly Vector4 AmberTop       = Hex(0xE8, 0xB7, 0x52, 1.00f);
    public static readonly Vector4 AmberBot       = Hex(0x4D, 0x31, 0x0D, 1.00f);
    public static readonly Vector4 AmberText      = Hex(0xFF, 0xF4, 0xD1, 1.00f);

    public static readonly Vector4 StoneBg        = Hex(0x3B, 0x32, 0x24, 1.00f);
    public static readonly Vector4 StoneHover     = Hex(0x4D, 0x41, 0x2F, 1.00f);
    public static readonly Vector4 StoneTop       = Hex(0x66, 0x57, 0x3D, 1.00f);
    public static readonly Vector4 StoneBot       = Hex(0x21, 0x1C, 0x14, 1.00f);
    public static readonly Vector4 StoneText      = Hex(0xE8, 0xDA, 0xB8, 1.00f);

    public static readonly Vector4 NavPillBg      = Hex(0x25, 0x1F, 0x33, 1.00f);
    public static readonly Vector4 NavPillBevel   = Hex(0x4C, 0x40, 0x69, 1.00f);
    public static readonly Vector4 NavPillText    = Hex(0xFF, 0xE6, 0x80, 1.00f);

    public static readonly Vector4 RunBadgeBg     = Hex(0x1D, 0x5C, 0x42, 1.00f);
    public static readonly Vector4 RunBadgeText   = Hex(0x8C, 0xFF, 0xC7, 1.00f);

    private readonly ISharedImmediateTexture? _logoTexture;
    private readonly IPluginLog _log;

    public PixelTheme(ITextureProvider textureProvider, IPluginLog log)
    {
        _log = log;
        try
        {
            _logoTexture = textureProvider.GetFromManifestResource(typeof(PixelTheme).Assembly, LogoResourceName);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "[PixelUI] 无法从内嵌资源加载像素 Logo。");
        }
    }

    public static float S(float v) => MathF.Round(v * ImGuiHelpers.GlobalScale);
    public static Vector2 Snap(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));

    public static Vector4 Hex(byte r, byte g, byte b, float a = 1f) =>
        new(r / 255f, g / 255f, b / 255f, a);

    public static uint U32(Vector4 c) => ImGui.ColorConvertFloat4ToU32(c);

    public StyleScope PushStyleScope() => new();

    public sealed class StyleScope : IDisposable
    {
        private bool _disposed;
        private readonly int _colorCount;
        private readonly int _varCount;

        public StyleScope()
        {
            int v = 0;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 1f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 2f); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(S(12), S(10))); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(S(8), S(4))); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(S(8), S(6))); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, S(12)); v++;
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, S(12)); v++;
            _varCount = v;

            int c = 0;
            ImGui.PushStyleColor(ImGuiCol.Text, TextPrimary); c++;
            ImGui.PushStyleColor(ImGuiCol.TextDisabled, TextMuted); c++;
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ShellBg); c++;
            ImGui.PushStyleColor(ImGuiCol.ChildBg, CardBg); c++;
            ImGui.PushStyleColor(ImGuiCol.PopupBg, CardBg); c++;
            ImGui.PushStyleColor(ImGuiCol.Border, BevelLight); c++;
            ImGui.PushStyleColor(ImGuiCol.BorderShadow, BorderDark); c++;
            ImGui.PushStyleColor(ImGuiCol.FrameBg, InsetBg); c++;
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, TabIdle); c++;
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, TabActive); c++;
            ImGui.PushStyleColor(ImGuiCol.TitleBg, HeaderBg); c++;
            ImGui.PushStyleColor(ImGuiCol.TitleBgActive, HeaderBg); c++;
            ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, HeaderBg); c++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, InsetBg); c++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, BevelDark); c++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, BevelLight); c++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, GoldMain); c++;
            ImGui.PushStyleColor(ImGuiCol.CheckMark, GoldBright); c++;
            ImGui.PushStyleColor(ImGuiCol.SliderGrab, Hex(0x9A, 0x64, 0x24)); c++;
            ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, Hex(0xBA, 0x7E, 0x32)); c++;
            ImGui.PushStyleColor(ImGuiCol.Button, StoneBg); c++;
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, StoneHover); c++;
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, TabActive); c++;
            ImGui.PushStyleColor(ImGuiCol.Header, TabActive); c++;
            ImGui.PushStyleColor(ImGuiCol.HeaderHovered, BevelDark); c++;
            ImGui.PushStyleColor(ImGuiCol.HeaderActive, BevelLight); c++;
            ImGui.PushStyleColor(ImGuiCol.Separator, BevelDark); c++;
            ImGui.PushStyleColor(ImGuiCol.SeparatorHovered, GoldMain); c++;
            ImGui.PushStyleColor(ImGuiCol.SeparatorActive, GoldBright); c++;
            ImGui.PushStyleColor(ImGuiCol.ResizeGrip, BevelLight); c++;
            ImGui.PushStyleColor(ImGuiCol.ResizeGripHovered, GoldMain); c++;
            ImGui.PushStyleColor(ImGuiCol.ResizeGripActive, GoldBright); c++;
            ImGui.PushStyleColor(ImGuiCol.Tab, TabIdle); c++;
            ImGui.PushStyleColor(ImGuiCol.TabHovered, BevelDark); c++;
            ImGui.PushStyleColor(ImGuiCol.TabActive, TabActive); c++;
            ImGui.PushStyleColor(ImGuiCol.TabUnfocused, TabIdle); c++;
            ImGui.PushStyleColor(ImGuiCol.TabUnfocusedActive, TabActive); c++;
            ImGui.PushStyleColor(ImGuiCol.TableHeaderBg, TabIdle); c++;
            ImGui.PushStyleColor(ImGuiCol.TableBorderStrong, BorderDark); c++;
            ImGui.PushStyleColor(ImGuiCol.TableBorderLight, BevelDark); c++;
            ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, Hex(0x28, 0x21, 0x17, 0.65f)); c++;
            ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, Hex(0xE8, 0xB7, 0x52, 0.30f)); c++;
            _colorCount = c;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ImGui.PopStyleColor(_colorCount);
            ImGui.PopStyleVar(_varCount);
        }
    }

    /// <summary>
    /// Draws the Dungeon Masonry tiled background and 3-layer gilded pixel border around the active window.
    /// </summary>
    public void DrawWindowChrome()
    {
        var dl = ImGui.GetWindowDrawList();
        var min = Snap(ImGui.GetWindowPos());
        var size = Snap(ImGui.GetWindowSize());
        var max = min + size;

        // Subtle tiled stone brick pattern across window background
        dl.PushClipRect(min, max, false);
        float brickW = MathF.Max(20f, S(32f));
        float brickH = MathF.Max(10f, S(16f));
        uint mortar = U32(MortarLine);
        uint stipple = U32(StoneStipple);

        int row = 0;
        for (float y = min.Y; y < max.Y; y += brickH, row++)
        {
            dl.AddLine(new Vector2(min.X, y), new Vector2(max.X, y), mortar, 2f);
            float offset = (row % 2 == 1) ? brickW * 0.5f : 0f;
            for (float x = min.X + offset; x < max.X; x += brickW)
            {
                dl.AddLine(new Vector2(x, y), new Vector2(x, MathF.Min(max.Y, y + brickH)), mortar, 2f);
                // Crisp 2x2 pixel stone texture speck inside alternating bricks
                if (((int)x + row * 7) % 3 == 0)
                {
                    var sp = new Vector2(x + 6f, y + 5f);
                    if (sp.X + 2f < max.X && sp.Y + 2f < max.Y)
                        dl.AddRectFilled(sp, sp + new Vector2(2f, 2f), stipple);
                }
            }
        }
        dl.PopClipRect();
    }

    /// <summary>
    /// Draws the outer gilded pixel frame and corner rivets on top of window contents so borders stay crisp.
    /// </summary>
    public void DrawWindowFrameOverlay()
    {
        var dl = ImGui.GetWindowDrawList();
        var min = Snap(ImGui.GetWindowPos());
        var max = min + Snap(ImGui.GetWindowSize());

        dl.PushClipRectFullScreen();
        // Outer dark indigo outline -> gold trim -> copper inner -> dark bronze recess
        dl.AddRect(min, max, U32(OutlineIndigo), 0f, ImDrawFlags.None, 3f);
        dl.AddRect(min + new Vector2(2f, 2f), max - new Vector2(2f, 2f), U32(GoldMain), 0f, ImDrawFlags.None, 2f);
        dl.AddRect(min + new Vector2(4f, 4f), max - new Vector2(4f, 4f), U32(CopperMid), 0f, ImDrawFlags.None, 1f);
        dl.AddRect(min + new Vector2(5f, 5f), max - new Vector2(5f, 5f), U32(BronzeInner), 0f, ImDrawFlags.None, 1f);

        // Four corner gilded pixel rivets
        uint rivetLight = U32(GoldBright);
        uint rivetDark = U32(BorderDark);
        Vector2[] corners =
        [
            new(min.X + 4f, min.Y + 4f),
            new(max.X - 8f, min.Y + 4f),
            new(min.X + 4f, max.Y - 8f),
            new(max.X - 8f, max.Y - 8f),
        ];
        foreach (var c in corners)
        {
            dl.AddRectFilled(c, c + new Vector2(4f, 4f), rivetDark);
            dl.AddRectFilled(c, c + new Vector2(2f, 2f), rivetLight);
        }
        dl.PopClipRect();
    }

    /// <summary>
    /// Draws the custom pixel header bar containing the transparent gothic-gold NewFolderThree logo,
    /// live FSD status & active navigation provider badges, compact toggle, and a pixel close button.
    /// </summary>
    public void DrawHeader(
        PixelFonts fonts,
        string versionTag,
        bool isRunning,
        string navProviderName,
        string subtitle,
        out bool toggleCompactClicked,
        out bool closeClicked)
    {
        toggleCompactClicked = false;
        closeClicked = false;
        var dl = ImGui.GetWindowDrawList();
        var winPos = Snap(ImGui.GetWindowPos());
        var winWidth = MathF.Round(ImGui.GetWindowSize().X);
        float headerH = S(56f);

        var hMin = new Vector2(winPos.X + 6f, winPos.Y + 6f);
        var hMax = new Vector2(winPos.X + winWidth - 6f, winPos.Y + 6f + headerH);

        // Header solid warm-dark band (no original brown brick background!)
        dl.AddRectFilledMultiColor(
            hMin,
            hMax,
            U32(Hex(0x21, 0x1A, 0x12, 1f)),
            U32(Hex(0x18, 0x13, 0x0E, 1f)),
            U32(Hex(0x16, 0x11, 0x0C, 1f)),
            U32(Hex(0x1D, 0x17, 0x10, 1f)));

        // Gilded stepped bottom divider under header
        dl.AddLine(new Vector2(hMin.X, hMax.Y - 3f), new Vector2(hMax.X, hMax.Y - 3f), U32(GoldMain), 1f);
        dl.AddLine(new Vector2(hMin.X, hMax.Y - 2f), new Vector2(hMax.X, hMax.Y - 2f), U32(BronzeShadow), 1f);
        dl.AddLine(new Vector2(hMin.X, hMax.Y - 1f), new Vector2(hMax.X, hMax.Y - 1f), U32(BorderDark), 2f);

        // Transparent NewFolderThree pixel logo (left-aligned, crisp aspect ratio) + version tag immediately after
        float logoTargetH = S(36f);
        float padX = S(12f);
        float logoRightX;
        float logoBottomY;
        if (_logoTexture != null && _logoTexture.TryGetWrap(out var wrap, out _))
        {
            float aspect = wrap.Height > 0 ? (float)wrap.Width / wrap.Height : (264f / 47f);
            float logoW = MathF.Round(logoTargetH * aspect);
            float logoY = MathF.Round(hMin.Y + (headerH - logoTargetH - 2f) * 0.5f);
            var lMin = new Vector2(hMin.X + padX, logoY);
            var lMax = lMin + new Vector2(logoW, logoTargetH);
            dl.AddImage(wrap.Handle, lMin, lMax);
            logoRightX = lMax.X;
            logoBottomY = lMax.Y;
        }
        else
        {
            using var _ = fonts.Push(PixelFontTier.Section);
            var textPos = Snap(new Vector2(hMin.X + padX, hMin.Y + S(16f)));
            var textSz = ImGui.CalcTextSize("NewFolderThree");
            dl.AddText(textPos + new Vector2(2f, 2f), U32(OutlineIndigo), "NewFolderThree");
            dl.AddText(textPos, U32(GoldBright), "NewFolderThree");
            logoRightX = textPos.X + textSz.X;
            logoBottomY = textPos.Y + textSz.Y;
        }

        if (!string.IsNullOrWhiteSpace(versionTag))
        {
            using var _ = fonts.Push(PixelFontTier.Small);
            var verSz = MeasureBadge(versionTag);
            var verMin = Snap(new Vector2(logoRightX + S(8f), logoBottomY - verSz.Y - S(2f)));
            DrawBadgeAt(dl, verMin, versionTag, TabIdle, BevelLight, GoldMain);
        }

        // Right-side controls: Close button + Compact toggle + live status pills + floor/dungeon subtitle
        float closeSize = S(24f);
        var closeMin = Snap(new Vector2(hMax.X - padX - closeSize, hMin.Y + S(8f)));
        ImGui.SetCursorScreenPos(closeMin);
        if (DrawPixelButton("##nft_win_close", "×", PixelButtonVariant.Stone, new Vector2(closeSize, closeSize)))
            closeClicked = true;

        using (fonts.Push(PixelFontTier.Small))
        {
            const string compactLabel = "精簡";
            float compactBtnW = MeasureModeToggleButtonWidth(compactLabel);
            var compactMin = Snap(new Vector2(closeMin.X - S(6f) - compactBtnW, closeMin.Y));
            ImGui.SetCursorScreenPos(compactMin);
            if (DrawPixelModeToggleButton("##nft_win_compact", compactLabel, isExpand: false, new Vector2(compactBtnW, closeSize)))
                toggleCompactClicked = true;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("切換為精簡模式（側邊豎條掛件，獨立記憶位置與大小）");

            float pillGap = S(6f);
            float rightEdge = compactMin.X - S(8f);
            float topRowY = hMin.Y + S(7f);

            string navText = $"已啟用導航引擎：{navProviderName}";
            var navSize = MeasureBadge(navText);
            var navMin = Snap(new Vector2(rightEdge - navSize.X, topRowY));
            DrawBadgeAt(dl, navMin, navText, NavPillBg, NavPillBevel, NavPillText);

            string runText = isRunning ? "● FSD 運行中" : "○ 待命";
            var runSize = MeasureBadge(runText);
            var runMin = Snap(new Vector2(navMin.X - pillGap - runSize.X, topRowY));
            DrawBadgeAt(
                dl,
                runMin,
                runText,
                isRunning ? RunBadgeBg : StoneBg,
                isRunning ? EmeraldTop : StoneTop,
                isRunning ? RunBadgeText : StoneText);

            if (!string.IsNullOrEmpty(subtitle))
            {
                var subSz = ImGui.CalcTextSize(subtitle);
                var subPos = Snap(new Vector2(closeMin.X + closeSize - subSz.X, topRowY + navSize.Y + S(4f)));
                dl.AddText(subPos, U32(TextMuted), subtitle);
            }
        }

        // Advance cursor cleanly below header
        ImGui.SetCursorScreenPos(new Vector2(winPos.X + S(12f), hMax.Y + S(4f)));
    }

    /// <summary>
    /// Draws the slim pixel header for Compact Mode (Scheme 2 refined):
    /// transparent pixel logo on the left, full status pill (● 運行中 / ○ 待命) + [⊞ 完整] + [×] on the right.
    /// </summary>
    public void DrawCompactHeader(
        PixelFonts fonts,
        bool isRunning,
        out bool expandClicked,
        out bool closeClicked)
    {
        expandClicked = false;
        closeClicked = false;
        var dl = ImGui.GetWindowDrawList();
        var winPos = Snap(ImGui.GetWindowPos());
        var winWidth = MathF.Round(ImGui.GetWindowSize().X);
        float headerH = S(38f);

        var hMin = new Vector2(winPos.X + 6f, winPos.Y + 6f);
        var hMax = new Vector2(winPos.X + winWidth - 6f, winPos.Y + 6f + headerH);

        dl.AddRectFilledMultiColor(
            hMin,
            hMax,
            U32(Hex(0x21, 0x1A, 0x12, 1f)),
            U32(Hex(0x18, 0x13, 0x0E, 1f)),
            U32(Hex(0x16, 0x11, 0x0C, 1f)),
            U32(Hex(0x1D, 0x17, 0x10, 1f)));

        dl.AddLine(new Vector2(hMin.X, hMax.Y - 3f), new Vector2(hMax.X, hMax.Y - 3f), U32(GoldMain), 1f);
        dl.AddLine(new Vector2(hMin.X, hMax.Y - 2f), new Vector2(hMax.X, hMax.Y - 2f), U32(BronzeShadow), 1f);
        dl.AddLine(new Vector2(hMin.X, hMax.Y - 1f), new Vector2(hMax.X, hMax.Y - 1f), U32(BorderDark), 2f);

        float padX = S(10f);
        float closeSize = S(22f);
        float ctrlY = MathF.Round(hMin.Y + (headerH - closeSize - 2f) * 0.5f);

        var closeMin = Snap(new Vector2(hMax.X - padX - closeSize, ctrlY));
        ImGui.SetCursorScreenPos(closeMin);
        if (DrawPixelButton("##nft_compact_close", "×", PixelButtonVariant.Stone, new Vector2(closeSize, closeSize)))
            closeClicked = true;

        float leftLimit;
        using (fonts.Push(PixelFontTier.Small))
        {
            const string expandLabel = "完整";
            float expandW = MeasureModeToggleButtonWidth(expandLabel);
            var expandMin = Snap(new Vector2(closeMin.X - S(5f) - expandW, ctrlY));
            ImGui.SetCursorScreenPos(expandMin);
            if (DrawPixelModeToggleButton("##nft_compact_expand", expandLabel, isExpand: true, new Vector2(expandW, closeSize)))
                expandClicked = true;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("切換回完整 6 分頁介面（獨立記憶位置與大小）");

            string runText = isRunning ? "● 運行中" : "○ 待命";
            var runSize = MeasureBadge(runText);
            float badgeY = MathF.Round(hMin.Y + (headerH - runSize.Y - 2f) * 0.5f);
            var runMin = Snap(new Vector2(expandMin.X - S(5f) - runSize.X, badgeY));
            DrawBadgeAt(
                dl,
                runMin,
                runText,
                isRunning ? RunBadgeBg : StoneBg,
                isRunning ? EmeraldTop : StoneTop,
                isRunning ? RunBadgeText : StoneText);
            leftLimit = runMin.X - S(8f);
        }

        // Fit logo cleanly inside remaining left space
        float maxLogoW = MathF.Max(60f, leftLimit - (hMin.X + padX));
        if (_logoTexture != null && _logoTexture.TryGetWrap(out var wrap, out _))
        {
            float aspect = wrap.Height > 0 ? (float)wrap.Width / wrap.Height : (264f / 47f);
            float logoH = S(22f);
            float logoW = MathF.Round(logoH * aspect);
            if (logoW > maxLogoW)
            {
                logoW = MathF.Round(maxLogoW);
                logoH = MathF.Round(logoW / aspect);
            }
            float logoY = MathF.Round(hMin.Y + (headerH - logoH - 2f) * 0.5f);
            var lMin = new Vector2(hMin.X + padX, logoY);
            dl.AddImage(wrap.Handle, lMin, lMin + new Vector2(logoW, logoH));
        }
        else
        {
            using var _ = fonts.Push(PixelFontTier.Body);
            dl.AddText(Snap(new Vector2(hMin.X + padX, ctrlY + S(2f))), U32(GoldBright), "NFT");
        }

        ImGui.SetCursorScreenPos(new Vector2(winPos.X + S(10f), hMax.Y + S(6f)));
    }

    public static void DrawCompactMetricRow(PixelFonts fonts, string label, string value, Vector4 valueColor)
    {
        using var _ = fonts.Push(PixelFontTier.Small);
        var dl = ImGui.GetWindowDrawList();
        var availW = MathF.Max(120f, MathF.Round(ImGui.GetContentRegionAvail().X));
        float rowH = MathF.Round(ImGui.GetTextLineHeight() + S(10f));
        var min = Snap(ImGui.GetCursorScreenPos());
        var max = min + new Vector2(availW, rowH);

        dl.AddRectFilled(min, max, U32(InsetBg));
        dl.AddRect(min, max, U32(BevelDark), 0f, ImDrawFlags.None, 1f);

        var labelSz = ImGui.CalcTextSize(label);
        var valSz = ImGui.CalcTextSize(value);
        float textY = MathF.Round(min.Y + (rowH - labelSz.Y) * 0.5f);
        float pad = S(8f);
        dl.AddText(new Vector2(MathF.Round(min.X + pad), textY), U32(TextMuted), label);

        float valLeftBound = min.X + pad + labelSz.X + S(8f);
        float valX = MathF.Max(valLeftBound, MathF.Round(max.X - pad - valSz.X));
        dl.PushClipRect(new Vector2(valLeftBound, min.Y), new Vector2(max.X - pad + 1f, max.Y), true);
        dl.AddText(new Vector2(valX, textY), U32(valueColor), value);
        dl.PopClipRect();

        ImGui.Dummy(new Vector2(availW, rowH));
    }

    public static Vector2 MeasureBadge(string text)
    {
        var sz = ImGui.CalcTextSize(text);
        return new Vector2(MathF.Round(sz.X + S(14f)), MathF.Round(sz.Y + S(6f)));
    }

    public static void DrawBadgeAt(ImDrawListPtr dl, Vector2 min, string text, Vector4 bg, Vector4 innerBevel, Vector4 fg)
    {
        var size = MeasureBadge(text);
        var max = min + size;
        dl.AddRectFilled(min, max, U32(bg));
        dl.AddRect(min, max, U32(BorderDark), 0f, ImDrawFlags.None, 2f);
        dl.AddLine(new Vector2(min.X + 2f, min.Y + 2f), new Vector2(max.X - 2f, min.Y + 2f), U32(innerBevel), 1f);
        var textSz = ImGui.CalcTextSize(text);
        var textPos = Snap(new Vector2(min.X + (size.X - textSz.X) * 0.5f, min.Y + (size.Y - textSz.Y) * 0.5f));
        dl.AddText(textPos, U32(fg), text);
    }

    public static void DrawInlineBadge(string text, Vector4 bg, Vector4 innerBevel, Vector4 fg)
    {
        var pos = Snap(ImGui.GetCursorScreenPos());
        var size = MeasureBadge(text);
        ImGui.Dummy(size);
        DrawBadgeAt(ImGui.GetWindowDrawList(), pos, text, bg, innerBevel, fg);
    }

    /// <summary>
    /// Draws a stone-carved horizontal pixel tab strip with gold top bevel on the active tab.
    /// </summary>
    public static void DrawPixelTabBar(string id, ref int activeIndex, ReadOnlySpan<string> labels, bool compact = false)
    {
        var dl = ImGui.GetWindowDrawList();
        var start = Snap(ImGui.GetCursorScreenPos());
        float availW = MathF.Round(ImGui.GetContentRegionAvail().X);
        float tabH = compact ? S(28f) : S(32f);
        float padX = compact ? S(11f) : S(14f);
        float gap = S(4f);

        // Tab strip trough background
        var stripMin = new Vector2(start.X - S(4f), start.Y);
        var stripMax = new Vector2(start.X + availW + S(4f), start.Y + tabH + S(4f));
        dl.AddRectFilled(stripMin, stripMax, U32(TabBarBg));
        dl.AddLine(new Vector2(stripMin.X, stripMax.Y - 1f), new Vector2(stripMax.X, stripMax.Y - 1f), U32(BorderDark), 2f);

        float x = start.X;
        float y = start.Y + S(3f);

        for (int i = 0; i < labels.Length; i++)
        {
            string label = labels[i];
            var textSz = ImGui.CalcTextSize(label);
            float w = MathF.Round(textSz.X + padX * 2f);
            if (x + w > start.X + availW && i > 0)
            {
                x = start.X;
                y += tabH + S(3f);
            }

            var tMin = Snap(new Vector2(x, y));
            var tMax = tMin + new Vector2(w, tabH);

            ImGui.SetCursorScreenPos(tMin);
            bool clicked = ImGui.InvisibleButton($"{id}_tab_{i}", new Vector2(w, tabH));
            bool hovered = ImGui.IsItemHovered();
            bool selected = activeIndex == i;
            if (clicked) activeIndex = i;

            Vector4 bg = selected ? TabActive : (hovered ? TabHover : TabIdle);
            Vector4 fg = selected ? GoldBright : (hovered ? TextPrimary : TextMuted);

            dl.AddRectFilled(tMin, tMax, U32(bg));
            dl.AddRect(tMin, tMax, U32(BorderDark), 0f, ImDrawFlags.None, 2f);
            if (selected)
            {
                dl.AddLine(new Vector2(tMin.X + 2f, tMin.Y + 2f), new Vector2(tMax.X - 2f, tMin.Y + 2f), U32(GoldMain), 2f);
                dl.AddLine(new Vector2(tMin.X + 2f, tMin.Y + 3f), new Vector2(tMin.X + 2f, tMax.Y - 1f), U32(BronzeShadow), 1f);
                dl.AddLine(new Vector2(tMax.X - 2f, tMin.Y + 3f), new Vector2(tMax.X - 2f, tMax.Y - 1f), U32(BronzeShadow), 1f);
                // Merge bottom edge cleanly into content area
                dl.AddLine(new Vector2(tMin.X + 2f, tMax.Y - 1f), new Vector2(tMax.X - 2f, tMax.Y - 1f), U32(TabActive), 2f);
            }
            else
            {
                dl.AddLine(new Vector2(tMin.X + 2f, tMin.Y + 2f), new Vector2(tMax.X - 2f, tMin.Y + 2f), U32(BevelDark), 1f);
            }

            var textPos = Snap(new Vector2(tMin.X + (w - textSz.X) * 0.5f, tMin.Y + (tabH - textSz.Y) * 0.5f));
            dl.AddText(textPos, U32(fg), label);

            x += w + gap;
        }

        ImGui.SetCursorScreenPos(new Vector2(start.X, y + tabH + S(8f)));
    }

    /// <summary>
    /// Draws a 3D pixel-beveled button in one of the 4 Dungeon Masonry semantic variants.
    /// </summary>
    public static bool DrawPixelButton(string id, string label, PixelButtonVariant variant, Vector2? fixedSize = null, Vector4? textColorOverride = null)
    {
        var textSz = ImGui.CalcTextSize(label);
        var size = fixedSize ?? new Vector2(MathF.Round(textSz.X + S(20f)), MathF.Round(textSz.Y + S(10f)));
        var min = Snap(ImGui.GetCursorScreenPos());
        var max = min + Snap(size);

        bool clicked = ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered();
        bool active = ImGui.IsItemActive();

        (Vector4 bg, Vector4 hover, Vector4 top, Vector4 bot, Vector4 fg) = variant switch
        {
            PixelButtonVariant.Start => (EmeraldBg, EmeraldHover, EmeraldTop, EmeraldBot, EmeraldText),
            PixelButtonVariant.Stop  => (CrimsonBg, CrimsonHover, CrimsonTop, CrimsonBot, CrimsonText),
            PixelButtonVariant.Amber => (AmberBg,   AmberHover,   AmberTop,   AmberBot,   AmberText),
            _                        => (StoneBg,   StoneHover,   StoneTop,   StoneBot,   StoneText),
        };
        if (textColorOverride.HasValue)
            fg = textColorOverride.Value;

        var dl = ImGui.GetWindowDrawList();
        var drawBg = hovered ? hover : bg;
        float pressOffset = active ? 1f : 0f;

        dl.AddRectFilled(min, max, U32(drawBg));
        dl.AddRect(min, max, U32(BorderDark), 0f, ImDrawFlags.None, 2f);
        dl.AddLine(new Vector2(min.X + 2f, min.Y + 2f), new Vector2(max.X - 2f, min.Y + 2f), U32(active ? bot : top), 2f);
        dl.AddLine(new Vector2(min.X + 2f, max.Y - 2f), new Vector2(max.X - 2f, max.Y - 2f), U32(active ? top : bot), 2f);

        var textPos = Snap(new Vector2(
            min.X + (size.X - textSz.X) * 0.5f,
            min.Y + (size.Y - textSz.Y) * 0.5f + pressOffset));
        dl.AddText(textPos, U32(fg), label);
        return clicked;
    }

    public static float MeasureModeToggleButtonWidth(string label)
    {
        float iconSize = MathF.Max(9f, MathF.Round(S(10f)));
        if (((int)iconSize & 1) == 0) iconSize += 1f;
        float iconGap = S(5f);
        var textSz = ImGui.CalcTextSize(label);
        return MathF.Round(iconSize + iconGap + textSz.X + S(14f));
    }

    /// <summary>
    /// Draws a stone pixel button with a crisp ImDrawList pixel-art [-] (compact) or [+] (expand) icon,
    /// avoiding Unicode box-math glyphs that may be absent from CJK font subsets.
    /// </summary>
    public static bool DrawPixelModeToggleButton(string id, string label, bool isExpand, Vector2 size)
    {
        var min = Snap(ImGui.GetCursorScreenPos());
        var max = min + Snap(size);

        bool clicked = ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered();
        bool active = ImGui.IsItemActive();

        var dl = ImGui.GetWindowDrawList();
        var drawBg = hovered ? StoneHover : StoneBg;
        float pressOffset = active ? 1f : 0f;

        dl.AddRectFilled(min, max, U32(drawBg));
        dl.AddRect(min, max, U32(BorderDark), 0f, ImDrawFlags.None, 2f);
        dl.AddLine(new Vector2(min.X + 2f, min.Y + 2f), new Vector2(max.X - 2f, min.Y + 2f), U32(active ? StoneBot : StoneTop), 2f);
        dl.AddLine(new Vector2(min.X + 2f, max.Y - 2f), new Vector2(max.X - 2f, max.Y - 2f), U32(active ? StoneTop : StoneBot), 2f);

        float iconSize = MathF.Max(9f, MathF.Round(S(10f)));
        if (((int)iconSize & 1) == 0) iconSize += 1f;
        float iconGap = S(5f);
        var textSz = ImGui.CalcTextSize(label);
        float totalW = iconSize + iconGap + textSz.X;

        float contentX = MathF.Round(min.X + (size.X - totalW) * 0.5f);
        float iconY = MathF.Round(min.Y + (size.Y - iconSize) * 0.5f + pressOffset);
        var iMin = new Vector2(contentX, iconY);
        var iMax = iMin + new Vector2(iconSize, iconSize);
        uint iconCol = U32(GoldBright);

        dl.AddRect(iMin, iMax, iconCol, 0f, ImDrawFlags.None, 1f);
        float midY = MathF.Floor((iMin.Y + iMax.Y) * 0.5f);
        dl.AddRectFilled(new Vector2(iMin.X + 2f, midY), new Vector2(iMax.X - 2f, midY + 1f), iconCol);
        if (isExpand)
        {
            float midX = MathF.Floor((iMin.X + iMax.X) * 0.5f);
            dl.AddRectFilled(new Vector2(midX, iMin.Y + 2f), new Vector2(midX + 1f, iMax.Y - 2f), iconCol);
        }

        var textPos = Snap(new Vector2(
            contentX + iconSize + iconGap,
            min.Y + (size.Y - textSz.Y) * 0.5f + pressOffset));
        dl.AddText(textPos, iconCol, label);
        return clicked;
    }

    public static void DrawSectionTitle(PixelFonts fonts, string title)
    {
        using var _ = fonts.Push(PixelFontTier.Section);
        ImGui.TextColored(GoldBright, $"◆ {title}");
    }

    public static void DrawPixelSeparator()
    {
        var dl = ImGui.GetWindowDrawList();
        var pos = Snap(ImGui.GetCursorScreenPos());
        float w = MathF.Round(ImGui.GetContentRegionAvail().X);
        ImGui.Dummy(new Vector2(w, S(8f)));
        float y = MathF.Round(pos.Y + S(3f));
        dl.AddLine(new Vector2(pos.X, y), new Vector2(pos.X + w, y), U32(BorderDark), 2f);
        dl.AddLine(new Vector2(pos.X, y + 2f), new Vector2(pos.X + w, y + 2f), U32(BevelDark), 1f);
    }

    private readonly record struct CardFrame(string Key, Vector2 Min, float Width, float PadX, float PadY, bool OpenedTable);
    private static readonly Stack<CardFrame> _cardStack = new();
    private static readonly Dictionary<string, float> _cardHeights = new(StringComparer.Ordinal);

    /// <summary>
    /// Begins a recessed pixel stone card safe for use inside ImGui.BeginTable (no nested ChannelsSplit).
    /// Uses a zero-padding 1-column inner layout table so GetContentRegionAvail().X enforces symmetrical
    /// left and right inner padding for every child widget, table, slider, and separator.
    /// </summary>
    public static bool BeginPixelCard(string id, PixelFonts fonts, string? title = null)
    {
        float padX = S(11f);
        float padY = S(9f);
        var min = Snap(ImGui.GetCursorScreenPos());
        float width = MathF.Max(120f, MathF.Round(ImGui.GetContentRegionAvail().X));
        float innerW = MathF.Max(80f, width - padX * 2f);

        if (_cardHeights.TryGetValue(id, out float cachedH) && cachedH > 0f)
        {
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(min, new Vector2(min.X + width, min.Y + cachedH), U32(CardBg));
        }

        ImGui.PushID(id);
        ImGui.SetCursorScreenPos(min + new Vector2(padX, padY));
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Vector2.Zero);
        bool opened = ImGui.BeginTable("##cardBody", 1,
            ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoHostExtendX,
            new Vector2(innerW, 0f));
        if (opened)
        {
            ImGui.TableSetupColumn("##c", ImGuiTableColumnFlags.WidthFixed, innerW);
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
        }
        ImGui.PopStyleVar();
        if (!opened)
            ImGui.BeginGroup();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + innerW);
        _cardStack.Push(new CardFrame(id, min, width, padX, padY, opened));

        if (!string.IsNullOrEmpty(title))
        {
            DrawSectionTitle(fonts, title);
            ImGui.Spacing();
        }
        return true;
    }

    public static void EndPixelCard()
    {
        var frame = _cardStack.Pop();
        ImGui.PopTextWrapPos();
        float contentBottomY = ImGui.GetCursorScreenPos().Y;
        if (frame.OpenedTable)
            ImGui.EndTable();
        else
            ImGui.EndGroup();
        ImGui.PopID();

        var itemMax = ImGui.GetItemRectMax();
        float bottomY = MathF.Max(itemMax.Y, contentBottomY);
        float actualH = MathF.Round(MathF.Max(frame.PadY * 2f + 20f, bottomY - frame.Min.Y + frame.PadY));
        _cardHeights[frame.Key] = actualH;
        var max = new Vector2(frame.Min.X + frame.Width, frame.Min.Y + actualH);

        var dl = ImGui.GetWindowDrawList();
        dl.AddRect(frame.Min, max, U32(BorderDark), 0f, ImDrawFlags.None, 2f);
        dl.AddRect(frame.Min + new Vector2(2f, 2f), max - new Vector2(2f, 2f), U32(BevelDark), 0f, ImDrawFlags.None, 1f);
        dl.AddLine(new Vector2(frame.Min.X + 3f, frame.Min.Y + 3f), new Vector2(max.X - 3f, frame.Min.Y + 3f), U32(BevelLight), 1f);

        ImGui.SetCursorScreenPos(new Vector2(frame.Min.X, frame.Min.Y + actualH + S(8f)));
        ImGui.Dummy(Vector2.Zero);
    }

    public void Dispose()
    {
        // ISharedImmediateTexture is owned by Dalamud's TextureProvider cache.
    }
}
