using DeepDungeon.Fsd.Core;

namespace DeepDungeon.Fsd.Runtime;

public sealed partial class FarmingSettings
{
    public uint DungeonId { get; set; } = 4;
    public int OrthosStartFloor { get; set; } = 1;
    public FarmingMode Mode { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? PalaceNormalSummit { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? HeavenOnHighNormalSummit { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? OrthosNormalSummit { get; set; }

    public bool OrthosHoard { get; set; }

    public FarmingMode GetMode(uint dungeonId) => dungeonId switch
    {
        1 => PalaceNormalSummit == true ? FarmingMode.NormalSummit : FarmingMode.DeepProgression,
        2 => HeavenOnHighNormalSummit == true ? FarmingMode.NormalSummit : FarmingMode.DeepProgression,
        3 when OrthosHoard => FarmingMode.Hoard,
        3 => OrthosNormalSummit == true ? FarmingMode.NormalSummit : FarmingMode.DeepProgression,
        _ => Mode
    };

    public void SetMode(uint dungeonId, FarmingMode mode)
    {
        switch (dungeonId)
        {
            case 1: PalaceNormalSummit = mode == FarmingMode.NormalSummit ? true : null; break;
            case 2: HeavenOnHighNormalSummit = mode == FarmingMode.NormalSummit ? true : null; break;
            case 3: OrthosHoard = mode == FarmingMode.Hoard; OrthosNormalSummit = mode == FarmingMode.NormalSummit ? true : null; break;
            default: Mode = mode; break;
        }
    }

    public bool AutoDeleteSaveWhenFull { get; set; }
    public int FullSaveDeletionSlot { get; set; } = 1;
    public bool RestartSummitAfterFailure { get; set; } = true;
    public Dictionary<string, FarmingPreferences> Preferences { get; set; } = new();

    public FarmingPreferences GetPreferences(FsdSettings legacy, FarmingMode? modeOverride = null)
    {
        var mode = modeOverride ?? Mode;
        if (RelicMaterial) return GetRelicMaterialPreferences();
        if (FreeExploration && mode == FarmingMode.DeepProgression) return GetFreeExplorationPreferences();
        string key = mode switch
        {
            FarmingMode.Hoard when DungeonId == 3 => "OrthosHoard:Create",
            FarmingMode.Hoard => "Hoard:Create",
            FarmingMode.Aetherpool => "Aetherpool:Prepared",
            FarmingMode.HoardDiscovery => "HoardDiscovery:Prepared",
            FarmingMode.NormalSummit => "NormalSummit:Create",
            _ => "DeepProgression:Create"
        };
        if (!Preferences.TryGetValue(key, out var value))
        {
            value = new FarmingPreferences
            {
                OpenGold = mode != FarmingMode.HoardDiscovery && legacy.NecromancerAutoOpenGoldChest,
                OpenSilver = mode == FarmingMode.Aetherpool || mode != FarmingMode.HoardDiscovery && legacy.NecromancerAutoOpenSilverChest,
                OpenBronze = mode == FarmingMode.Aetherpool || mode != FarmingMode.HoardDiscovery && legacy.NecromancerAutoOpenBronzeChest,
                Cycles = legacy.NecromancerFsdLoopCount,
                Infinite = legacy.NecromancerFsdLoopInfinite
            };
            Preferences.Add(key, value);
        }
        value.BandedEnabled ??= mode == FarmingMode.Hoard && legacy.NecromancerAutoBandedFarmEnabled;
        var targets = FarmingTargetPolicy.Constrain(mode, new(value.BandedEnabled.Value,
            value.OpenGold, value.OpenSilver, value.OpenBronze));
        value.BandedEnabled = targets.Hoard;
        value.OpenGold = targets.Gold;
        value.OpenSilver = targets.Silver;
        value.OpenBronze = targets.Bronze;
        return value;
    }
}

public class FarmingPreferences
{
    public bool ContinueOnFailure { get; set; }
    public bool? BandedEnabled { get; set; }
    public bool OpenGold { get; set; }
    public bool OpenSilver { get; set; }
    public bool OpenBronze { get; set; }
    public int Cycles { get; set; } = 1;
    public bool Infinite { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepSave { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int SecondSaveStart { get; set; }
}
