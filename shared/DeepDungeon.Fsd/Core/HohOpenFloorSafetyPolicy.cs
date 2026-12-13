namespace DeepDungeon.Fsd.Core;

public enum HohOpenFloorSafetyAction
{
    Continue,
    Wait,
    DispatchSafety
}

public readonly record struct HohOpenFloorSafetySnapshot(
    bool Applies,
    bool CompletedOrAbandoned,
    bool SafetyActiveOrConfirmed,
    bool PomandersAllowed,
    bool SafetyAvailable,
    bool PendingSafety,
    bool CanAttemptUse,
    int RejectedDispatches,
    int ElapsedWaitMilliseconds);

/// <summary>
/// On Heaven-on-High floors 90-99, open-floor (hall) layouts cast Safety before
/// normal floor work in any mode; unavailability or cast failure never stops the run.
/// </summary>
public static class HohOpenFloorSafetyPolicy
{
    public const uint HeavenOnHighDungeonId = 2;
    public const int FirstFloor = 90;
    public const int LastFloor = 99;
    public const int MaximumRejectedDispatches = 2;
    public const int MaximumWaitMilliseconds = 8_000;

    public static bool AppliesToFloor(uint dungeonId, int floor, byte layoutInitializationType, bool isBossFloor) =>
        !isBossFloor &&
        floor is >= FirstFloor and <= LastFloor &&
        FloorTerrainProfile.IsHohOpenFloor(dungeonId, layoutInitializationType);

    public static HohOpenFloorSafetyAction Decide(in HohOpenFloorSafetySnapshot snapshot)
    {
        if (!snapshot.Applies || snapshot.CompletedOrAbandoned || snapshot.SafetyActiveOrConfirmed)
            return HohOpenFloorSafetyAction.Continue;

        if (snapshot.PendingSafety)
            return HohOpenFloorSafetyAction.Wait;

        if (!snapshot.PomandersAllowed || !snapshot.SafetyAvailable)
            return HohOpenFloorSafetyAction.Continue;

        if (snapshot.RejectedDispatches >= MaximumRejectedDispatches ||
            snapshot.ElapsedWaitMilliseconds >= MaximumWaitMilliseconds)
            return HohOpenFloorSafetyAction.Continue;

        return snapshot.CanAttemptUse
            ? HohOpenFloorSafetyAction.DispatchSafety
            : HohOpenFloorSafetyAction.Wait;
    }
}
