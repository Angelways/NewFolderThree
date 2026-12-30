namespace DeepDungeon.Fsd.Core;

public static class AutoFoodPolicy
{
    public const uint WellFedStatusId = 48;
    public const uint ItemsProhibitedStatusId = 1094;
    public const uint MealItemUiCategoryId = 46;
    public const float RefreshThresholdSeconds = 300f; // Fixed 5-minute threshold
    public const long RetryCooldownMilliseconds = 3000;

    public static bool IsWithinScope(bool onlyInDeepDungeonOrFsd, bool fsdActive, bool inDeepDungeon) =>
        !onlyInDeepDungeonOrFsd || fsdActive || inDeepDungeon;

    public static (bool IsHq, int Count) ResolveAvailableQuality(
        bool preferHq,
        bool fallbackToNq,
        int hqCount,
        int nqCount)
    {
        if (preferHq)
        {
            if (hqCount > 0) return (true, hqCount);
            if (fallbackToNq && nqCount > 0) return (false, nqCount);
            return (true, 0);
        }

        return (false, Math.Max(0, nqCount));
    }

    public static bool NeedsRefresh(bool hasWellFed, float wellFedRemainingSeconds) =>
        !hasWellFed || wellFedRemainingSeconds < RefreshThresholdSeconds;

    public static bool ShouldAttemptEat(
        bool enabled,
        uint selectedItemId,
        int availableCount,
        bool isPvP,
        bool isDead,
        bool isTransitioning,
        bool isBusyOrOccupied,
        bool inCombat,
        bool isCasting,
        bool actionsBlocked,
        bool itemsProhibited,
        bool playerIncapacitated,
        bool hasWellFed,
        float wellFedRemainingSeconds,
        long nowTickMs,
        long lastAttemptTickMs)
    {
        if (!enabled || selectedItemId == 0 || availableCount <= 0)
            return false;
        if (isPvP || isDead || isTransitioning || isBusyOrOccupied || inCombat || isCasting ||
            actionsBlocked || itemsProhibited || playerIncapacitated)
            return false;
        if (!NeedsRefresh(hasWellFed, wellFedRemainingSeconds))
            return false;
        if (lastAttemptTickMs != 0 && nowTickMs - lastAttemptTickMs < RetryCooldownMilliseconds)
            return false;
        return true;
    }
}
