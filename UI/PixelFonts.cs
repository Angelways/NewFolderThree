using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace NewFolderThree.UI;

internal enum PixelFontTier
{
    Small,
    Body,
    Section,
}

/// <summary>
/// Crisp pixel-snapped managed font atlas matching OCNFarmer's HarmonyOS Sans SC setup,
/// with automatic Windows YaHei CJK merge fallback for Traditional Chinese glyphs and symbol support.
/// </summary>
internal sealed class PixelFonts : IDisposable
{
    private const float BaseSizeSmall = 14.0f;
    private const float BaseSizeBody = 16.0f;
    private const float BaseSizeSection = 17.5f;
    private const float DefaultScale = 1.05f;

    private readonly IFontAtlas? _atlas;
    private readonly IFontHandle? _small;
    private readonly IFontHandle? _body;
    private readonly IFontHandle? _section;
    private bool _disposed;

    public PixelFonts(IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        try
        {
            var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var userFontsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft",
                "Windows",
                "Fonts");
            var pluginDir = pluginInterface.AssemblyLocation.DirectoryName ?? AppContext.BaseDirectory;
            var bundledFontsDir = Path.Combine(pluginDir, "Fonts");

            string? yaheiRegularPath = FindFirstExisting(
                Path.Combine(fontsDir, "msyh.ttc"),
                Path.Combine(fontsDir, "Deng.ttf"),
                Path.Combine(fontsDir, "simhei.ttf"));
            string? yaheiBoldPath = FindFirstExisting(
                Path.Combine(fontsDir, "msyhbd.ttc"),
                Path.Combine(fontsDir, "Dengb.ttf"),
                yaheiRegularPath);
            int yaheiRegNo = !string.IsNullOrEmpty(yaheiRegularPath) && yaheiRegularPath.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            int yaheiBoldNo = !string.IsNullOrEmpty(yaheiBoldPath) && yaheiBoldPath.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

            string? harmonyRegularPath = FindFirstExisting(
                Path.Combine(bundledFontsDir, "HarmonyOS_Sans_SC_Regular.ttf"),
                Path.Combine(pluginDir, "HarmonyOS_Sans_SC_Regular.ttf"),
                Path.Combine(userFontsDir, "HarmonyOS_Sans_SC_Regular.ttf"),
                Path.Combine(fontsDir, "HarmonyOS_Sans_SC_Regular.ttf"));
            string? harmonyBoldPath = FindFirstExisting(
                Path.Combine(bundledFontsDir, "HarmonyOS_Sans_SC_Bold.ttf"),
                Path.Combine(bundledFontsDir, "HarmonyOS_Sans_SC_Medium.ttf"),
                Path.Combine(pluginDir, "HarmonyOS_Sans_SC_Bold.ttf"),
                Path.Combine(userFontsDir, "HarmonyOS_Sans_SC_Bold.ttf"),
                Path.Combine(fontsDir, "HarmonyOS_Sans_SC_Bold.ttf"),
                harmonyRegularPath);

            string? symbolPath = FindFirstExisting(
                Path.Combine(fontsDir, "seguisym.ttf"),
                Path.Combine(fontsDir, "seguiemj.ttf"));

            bool useHarmony = !string.IsNullOrEmpty(harmonyRegularPath);
            string? regPath = useHarmony ? harmonyRegularPath : yaheiRegularPath;
            string? bldPath = useHarmony ? (harmonyBoldPath ?? harmonyRegularPath) : (yaheiBoldPath ?? yaheiRegularPath);
            if (string.IsNullOrEmpty(regPath))
            {
                log.Warning("[PixelUI] 未找到 HarmonyOS Sans SC 或系统中文 UI 字体，回退至卫月默认字体。");
                return;
            }

            int regNo = useHarmony ? 0 : yaheiRegNo;
            int bldNo = useHarmony ? 0 : yaheiBoldNo;
            string? regFallback = useHarmony ? yaheiRegularPath : null;
            string? bldFallback = useHarmony ? (yaheiBoldPath ?? yaheiRegularPath) : null;
            string tag = useHarmony ? "Harmony" : "YaHei";

            _atlas = pluginInterface.UiBuilder.CreateFontAtlas(
                FontAtlasAutoRebuildMode.Async,
                isGlobalScaled: true,
                debugName: $"NewFolderThree-{tag}");

            float sSmall = MathF.Round(BaseSizeSmall * DefaultScale);
            float sBody = MathF.Round(BaseSizeBody * DefaultScale);
            float sSection = MathF.Round(BaseSizeSection * DefaultScale);

            _small = CreateTierHandle(_atlas, regPath, regNo, regFallback, yaheiRegNo, symbolPath, sSmall, $"NFT-{tag}-Small");
            _body = CreateTierHandle(_atlas, regPath, regNo, regFallback, yaheiRegNo, symbolPath, sBody, $"NFT-{tag}-Body");
            _section = CreateTierHandle(_atlas, bldPath ?? regPath, bldNo, bldFallback, yaheiBoldNo, symbolPath, sSection, $"NFT-{tag}-Section");
        }
        catch (Exception ex)
        {
            log.Warning(ex, "[PixelUI] HarmonyOS 字体图集初始化失败，回退至卫月默认字体。");
            Dispose();
        }
    }

    private static IFontHandle CreateTierHandle(
        IFontAtlas fontAtlas,
        string fontPath,
        int fontNo,
        string? fallbackPath,
        int fallbackFontNo,
        string? symbolPath,
        float sizePx,
        string name)
    {
        return fontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
        {
            var cfg = new SafeFontConfig
            {
                FontNo = fontNo,
                SizePx = sizePx,
                OversampleH = 1,
                OversampleV = 1,
                PixelSnapH = true,
                GlyphRanges = FullCjkGlyphRanges,
                Name = name,
            };
            var primary = tk.AddFontFromFile(fontPath, in cfg);

            if (!string.IsNullOrEmpty(fallbackPath) && !string.Equals(fallbackPath, fontPath, StringComparison.OrdinalIgnoreCase))
            {
                var fbCfg = new SafeFontConfig
                {
                    FontNo = fallbackFontNo,
                    SizePx = sizePx,
                    OversampleH = 1,
                    OversampleV = 1,
                    PixelSnapH = true,
                    MergeFont = primary,
                    GlyphRanges = FullCjkGlyphRanges,
                    Name = $"{name}-Fallback",
                };
                tk.AddFontFromFile(fallbackPath, in fbCfg);
            }

            if (!string.IsNullOrEmpty(symbolPath))
            {
                var symCfg = new SafeFontConfig
                {
                    SizePx = sizePx,
                    OversampleH = 1,
                    OversampleV = 1,
                    PixelSnapH = true,
                    MergeFont = primary,
                    GlyphRanges = SymbolGlyphRanges,
                    Name = $"{name}-Sym",
                };
                tk.AddFontFromFile(symbolPath, in symCfg);
            }
        }));
    }

    // Full CJK Unified Ideographs so both Simplified & Traditional Chinese UI strings render without missing glyphs.
    private static readonly ushort[] FullCjkGlyphRanges =
    [
        0x0020, 0x00FF,
        0x2000, 0x206F,
        0x2150, 0x21FF,
        0x2460, 0x24FF,
        0x3000, 0x30FF,
        0x4E00, 0x9FFF,
        0xFF00, 0xFFEF,
        0,
    ];

    private static readonly ushort[] SymbolGlyphRanges =
    [
        0x25A0, 0x25FF, // Geometric Shapes (▶ ■ ◆ ● ○ ◎ ▣)
        0x2600, 0x27BF, // Misc Symbols & Dingbats (★ ✦ ✓ ⚔ ⚠)
        0,
    ];

    private static string? FindFirstExisting(params string?[] candidates)
    {
        foreach (var path in candidates)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                return path;
        }
        return null;
    }

    public IDisposable Push(PixelFontTier tier)
    {
        if (_disposed) return NoopScope.Instance;
        var handle = tier switch
        {
            PixelFontTier.Small => _small,
            PixelFontTier.Section => _section,
            _ => _body,
        };
        if (handle is { Available: true }) return handle.Push();
        if (_body is { Available: true }) return _body.Push();
        return NoopScope.Instance;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _small?.Dispose(); } catch { }
        try { _body?.Dispose(); } catch { }
        try { _section?.Dispose(); } catch { }
        try { _atlas?.Dispose(); } catch { }
    }

    private sealed class NoopScope : IDisposable
    {
        public static readonly NoopScope Instance = new();
        public void Dispose() { }
    }
}
