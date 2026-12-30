namespace DeepDungeon.Fsd.Core;

[Serializable]
public sealed class DeepDungeonSpeedProfile
{
    public bool Enabled { get; set; }
    public float SpeedAddition { get; set; } = 0.5f;
    public bool MaxAcceleration { get; set; }
}

public static class PotdMovementSpeedPolicy
{
    public const uint PalaceOfTheDeadDungeonId = 1;
    public const uint HeavenOnHighDungeonId = 2;
    public const uint EurekaOrthosDungeonId = 3;
    public const uint PilgrimsTraverseDungeonId = 4;
    public const int PalaceOfTheDeadMaximumFloor = 200;
    public const int HeavenOnHighMaximumFloor = 100;
    public const int EurekaOrthosMaximumFloor = 100;
    public const int PilgrimsTraverseMaximumFloor = 100;

    public static DeepDungeonSpeedProfile ResolveProfile(
        IDictionary<uint, DeepDungeonSpeedProfile> profiles,
        uint dungeonId,
        bool legacyEnabled,
        float legacyAddition,
        bool legacyMaxAcceleration)
    {
        if (profiles.TryGetValue(dungeonId, out var profile) && profile != null)
        {
            profile.SpeedAddition = float.IsFinite(profile.SpeedAddition)
                ? Math.Clamp(profile.SpeedAddition, 0f, 5f)
                : 0f;
            return profile;
        }

        bool inheritLegacy = dungeonId is PalaceOfTheDeadDungeonId or HeavenOnHighDungeonId or EurekaOrthosDungeonId;
        float defaultAddition = inheritLegacy && float.IsFinite(legacyAddition)
            ? Math.Clamp(legacyAddition, 0f, 5f)
            : 0.5f;
        profile = new DeepDungeonSpeedProfile
        {
            Enabled = inheritLegacy && legacyEnabled,
            SpeedAddition = defaultAddition,
            MaxAcceleration = inheritLegacy && legacyMaxAcceleration
        };
        if (IsSupportedDungeon(dungeonId))
            profiles[dungeonId] = profile;
        return profile;
    }

    public static bool IsSupportedDungeon(uint dungeonId) =>
        dungeonId is PalaceOfTheDeadDungeonId or HeavenOnHighDungeonId
            or EurekaOrthosDungeonId or PilgrimsTraverseDungeonId;

    public static bool IsEligibleFloor(uint dungeonId, int floor) => dungeonId switch
    {
        PalaceOfTheDeadDungeonId => floor >= 1 && floor <= PalaceOfTheDeadMaximumFloor &&
            (floor % 10 != 0 || floor == PalaceOfTheDeadMaximumFloor),
        HeavenOnHighDungeonId => floor >= 1 && floor <= HeavenOnHighMaximumFloor && floor % 10 != 0,
        EurekaOrthosDungeonId => floor >= 1 && floor <= EurekaOrthosMaximumFloor,
        PilgrimsTraverseDungeonId => floor >= 1 && floor <= PilgrimsTraverseMaximumFloor,
        _ => false
    };

    public static int MaximumFloor(uint dungeonId) => dungeonId switch
    {
        PalaceOfTheDeadDungeonId => PalaceOfTheDeadMaximumFloor,
        HeavenOnHighDungeonId => HeavenOnHighMaximumFloor,
        EurekaOrthosDungeonId => EurekaOrthosMaximumFloor,
        PilgrimsTraverseDungeonId => PilgrimsTraverseMaximumFloor,
        _ => 0
    };

    public static float EstimateNavigationSpeed(
        uint dungeonId, int floor, float targetSpeed, float baseSpeed,
        float multiplierAddition, bool adjustmentAllowed)
    {
        // The native target speed already includes any active multiplier adjustment.
        if (float.IsFinite(targetSpeed) && targetSpeed > 0f)
            return targetSpeed;

        float fallbackSpeed = float.IsFinite(baseSpeed) && baseSpeed > 0f ? baseSpeed : 6f;
        return adjustmentAllowed && IsEligibleFloor(dungeonId, floor) && float.IsFinite(multiplierAddition)
            ? fallbackSpeed * (1f + multiplierAddition)
            : fallbackSpeed;
    }
}
