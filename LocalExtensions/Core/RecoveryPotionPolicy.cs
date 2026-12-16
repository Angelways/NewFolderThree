namespace DeepDungeon.Fsd.Core;

/// <summary>Sample current HP every update. Only actual dispatch attempts impose a retry delay.</summary>
public sealed class RecoveryPotionPolicy
{
    private long _retryAt;

    public bool Due(long now, uint hp, uint maxHp, int threshold, bool maintainDarkRecovery,
        bool recoveryActive, bool casting)
    {
        return hp > 0 && maxHp > 0 && !casting && !recoveryActive && now >= _retryAt &&
            (maintainDarkRecovery || (long)hp * 100 < (long)maxHp * threshold);
    }

    public void Attempted(long now, bool accepted) => _retryAt = now + (accepted ? 1000 : 200);
}
