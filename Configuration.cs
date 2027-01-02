using System.Security.Cryptography;
using Dalamud.Configuration;
using Dalamud.Plugin;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;

namespace NewFolderThree;

[Serializable]
public sealed class Configuration : IPluginConfiguration, IFsdSettingsStore
{
    [NonSerialized]
    private IDalamudPluginInterface? _pluginInterface;

    public int Version { get; set; } = 1;
    public FsdSettings Fsd { get; set; } = new();
    public float MovementYSubtract { get; set; }
    public bool AutoYAxisAdjustment { get; set; }
    public bool MovementYDisableInParty { get; set; }
    public bool PotdSpeedEnabled { get; set; }
    public float PotdSpeedAddition { get; set; } = 0.5f;
    public bool PotdMaxAcceleration { get; set; }
    public Dictionary<uint, DeepDungeonSpeedProfile> DeepDungeonSpeedProfiles { get; set; } = new();
    public bool PtKnockbackPreventionEnabled { get; set; } = true;
    public bool DeepDungeonForceMoveEnabled { get; set; } = true;
    public bool BuiltInMachinistRotationEnabled { get; set; } = true;
    public SmartAoeMode MachinistSmartAoeMode { get; set; } = SmartAoeMode.SmartOnRestrictedFloors;
    public float MachinistSmartAoeBuffer { get; set; } = 2.0f;
    public bool MachinistAutoDisableRsr { get; set; } = true;
    public bool MachinistActiveOutsideFsdInDeepDungeon { get; set; }
    public bool BuiltInBlackMageRotationEnabled { get; set; } = true;
    public BlmSmartAoeMode BlackMageSmartAoeMode { get; set; } = BlmSmartAoeMode.DungeonRecommended;
    public float BlackMageSmartAoeBuffer { get; set; } = 2.0f;
    public bool BlackMageAutoDisableExternalAcr { get; set; } = true;
    public bool BlackMageActiveOutsideFsdInDeepDungeon { get; set; }
    public bool AutoFoodEnabled { get; set; }
    public uint AutoFoodItemId { get; set; }
    public bool AutoFoodItemIsHq { get; set; }
    public bool AutoFoodOnlyInDeepDungeonOrFsd { get; set; } = true;
    public bool AutoFoodFallbackToNq { get; set; } = true;
    public bool CommunityTelemetryEnabled { get; set; } = true;
    public string CommunityEvidenceInstallationToken { get; set; } = string.Empty;
    public bool CompactUiMode { get; set; }
    public bool CompactMiniMapExpanded { get; set; }
    public float? CompactHeightCollapsed { get; set; }
    public float? CompactHeightExpanded { get; set; }

    public void Initialize(IDalamudPluginInterface pluginInterface)
        => _pluginInterface = pluginInterface ?? throw new ArgumentNullException(nameof(pluginInterface));

    public FsdSettings Load() => Fsd ?? throw new InvalidOperationException("Standalone FSD settings are missing.");

    public void Refresh(FsdSettings settings)
    {
        if (!ReferenceEquals(settings, Fsd))
            throw new InvalidOperationException("Standalone FSD settings store received an unknown settings instance.");
    }

    public void Save(FsdSettings settings)
    {
        if (!ReferenceEquals(settings, Fsd))
            throw new InvalidOperationException("Standalone FSD settings store received an unknown settings instance.");
        (_pluginInterface ?? throw new InvalidOperationException("Standalone configuration is not initialized."))
            .SavePluginConfig(this);
    }

    public void SavePluginConfig()
        => (_pluginInterface ?? throw new InvalidOperationException("Standalone configuration is not initialized."))
            .SavePluginConfig(this);

    public DeepDungeonSpeedProfile GetSpeedProfile(uint dungeonId)
    {
        DeepDungeonSpeedProfiles ??= new Dictionary<uint, DeepDungeonSpeedProfile>();
        return PotdMovementSpeedPolicy.ResolveProfile(
            DeepDungeonSpeedProfiles, dungeonId, PotdSpeedEnabled, PotdSpeedAddition, PotdMaxAcceleration);
    }

    public string GetOrCreateCommunityEvidenceInstallationToken()
    {
        if (IsLowerHex(CommunityEvidenceInstallationToken, 32))
            return CommunityEvidenceInstallationToken;

        CommunityEvidenceInstallationToken =
            Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        (_pluginInterface ?? throw new InvalidOperationException("Standalone configuration is not initialized."))
            .SavePluginConfig(this);
        return CommunityEvidenceInstallationToken;
    }

    private static bool IsLowerHex(string value, int expectedLength)
    {
        if (value.Length != expectedLength)
            return false;
        foreach (char character in value)
        {
            if (character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))
                return false;
        }
        return true;
    }
}
