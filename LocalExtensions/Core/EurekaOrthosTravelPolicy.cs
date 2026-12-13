namespace DeepDungeon.Fsd.Core;

public enum RelayDialogAction
{
    None,
    AdvanceTalk,
    ConfirmYes
}

public static class EurekaOrthosTravelPolicy
{
    public const uint MorDhonaAetheryteId = 24;
    public const ushort MorDhonaTerritoryId = 156;
    public const uint RelayNpcDataId = 1044509;
    public const uint EntranceNpcDataId = 1044504;
    public const float RelayTeleportThresholdMeters = 80f;
    public const float RelayWalkOnlyDistanceMeters = 25f;
    public const float EntranceZoneRadiusMeters = 50f;
    public const float StrictNpcInteractMaxDistance = 1.0f;

    public static bool IsWithinStrictNpcDistance(float distanceToNpc) =>
        float.IsFinite(distanceToNpc) && distanceToNpc < StrictNpcInteractMaxDistance;

    public static bool IsInEntranceZone(bool hasRelay, float distanceToEntrance, float entranceZoneRadius) =>
        !hasRelay || (float.IsFinite(distanceToEntrance) && distanceToEntrance <= entranceZoneRadius);

    public static bool NeedsZoneTeleport(
        uint currentTerritory,
        uint targetTerritory,
        bool hasRelay,
        bool inEntranceZone,
        float distanceToRelay)
    {
        if (currentTerritory != targetTerritory)
            return true;
        return hasRelay && !inEntranceZone && (!float.IsFinite(distanceToRelay) || distanceToRelay > RelayTeleportThresholdMeters);
    }

    public static RelayDialogAction SelectRelayDialogAction(bool selectYesnoReady, bool talkReady)
    {
        // SelectYesno opens while Talk remains visible underneath, so confirmation always takes precedence.
        if (selectYesnoReady)
            return RelayDialogAction.ConfirmYes;
        if (talkReady)
            return RelayDialogAction.AdvanceTalk;
        return RelayDialogAction.None;
    }

    public static bool ShouldMount(
        bool canMount,
        bool directWalkOnly,
        bool isRelayLeg,
        bool teleportRequested,
        float distanceToDestination,
        float maxInteractDistance)
    {
        if (!canMount || directWalkOnly || !float.IsFinite(distanceToDestination))
            return false;
        if (isRelayLeg)
            return distanceToDestination > RelayWalkOnlyDistanceMeters;
        return teleportRequested || distanceToDestination > maxInteractDistance;
    }
}

public static class RecommendedJobPolicy
{
    public const uint BlackMageJobId = 25;

    public static bool IsRecommended(uint dungeonId, uint jobId) => dungeonId switch
    {
        3 => jobId == BlackMageJobId,
        4 => jobId is BlackMageJobId or PotdMachinistActionPolicy.MachinistJobId,
        _ => true
    };

    public static bool TryGetWarning(uint dungeonId, uint jobId, out string message)
    {
        if (IsRecommended(dungeonId, jobId))
        {
            message = string.Empty;
            return false;
        }

        message = dungeonId switch
        {
            3 => "正統優雷卡推薦使用黑魔法師。",
            4 => "朝聖交錯路推薦使用黑魔法師或機工士。",
            _ => string.Empty
        };
        return message.Length > 0;
    }
}
