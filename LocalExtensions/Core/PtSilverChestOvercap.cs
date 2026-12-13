using System.Collections.Generic;

namespace DeepDungeon.Fsd.Core;

public enum PtSilverChestRelief { Ready, Waiting, Use, Skip }

/// <summary>One relief window per silver chest on a floor, shared by route rebuilds and interaction.</summary>
public sealed class PtSilverChestOvercap
{
    public const int ReliefWindowMilliseconds = 8000;
    private readonly Dictionary<uint, long> _deadlines = new();
    private readonly HashSet<uint> _abandoned = new();

    public bool IsAbandoned(uint chestId) => _abandoned.Contains(chestId);
    public void ObserveSpace(uint chestId) => _deadlines.Remove(chestId);

    public bool Abandon(uint chestId)
    {
        _deadlines.Remove(chestId);
        return _abandoned.Add(chestId);
    }

    public PtSilverChestRelief EvaluateWithoutReply(uint chestId, long now, int stock, bool hasDispatched,
        bool awaitingReply)
    {
        if (IsAbandoned(chestId)) return PtSilverChestRelief.Skip;
        if (stock is >= 0 and < 3) ObserveSpace(chestId);
        // A full inventory still allows a silver chest to award gear. Let the first interaction run.
        if (stock < 3 || !hasDispatched) return PtSilverChestRelief.Ready;
        if (ReliefWindowExpired(chestId, now)) return PtSilverChestRelief.Skip;
        return awaitingReply ? PtSilverChestRelief.Waiting : PtSilverChestRelief.Ready;
    }

    private bool ReliefWindowExpired(uint chestId, long now)
    {
        if (_deadlines.TryGetValue(chestId, out var deadline)) return now >= deadline;
        _deadlines.Add(chestId, now + ReliefWindowMilliseconds);
        return false;
    }

    public PtSilverChestRelief Evaluate(uint chestId, long now, int stock, bool itemPending,
        bool eligibleItem, bool atChest)
    {
        if (IsAbandoned(chestId)) return PtSilverChestRelief.Skip;
        if (stock is >= 0 and < 3)
        {
            ObserveSpace(chestId);
            return PtSilverChestRelief.Ready;
        }
        if (atChest && ReliefWindowExpired(chestId, now)) return PtSilverChestRelief.Skip;
        if (stock < 0 || itemPending || !eligibleItem) return PtSilverChestRelief.Waiting;
        return PtSilverChestRelief.Use;
    }
}
