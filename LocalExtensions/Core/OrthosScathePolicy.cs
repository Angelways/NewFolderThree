namespace DeepDungeon.Fsd.Core;

public sealed class OrthosScathePolicy
{
    public const uint Scathe = 156;
    // EO93 alternated ~400 ms of retreat with ~500 ms of standing.
    private const int HoldMs = 1500;
    private ulong _target;
    private int _floor;
    private long _until;
    private long _nextAttempt;
    private int _rejected;
    private long _yieldUntil;

    public bool Update(long now, uint dungeon, int floor, uint job, ulong target, bool retreating)
    {
        if (target == 0 || job != 25 || dungeon != 3 || floor is < 93 or > 98)
            return Reset();
        if (_target != target || _floor != floor || now >= _until)
            Reset();
        if (now < _yieldUntil) return false;
        if (retreating)
        {
            _target = target;
            _floor = floor;
            _until = now + HoldMs;
        }
        return _target != 0;
    }

    public bool Reset()
    {
        _target = 0;
        _until = 0;
        _nextAttempt = 0;
        _rejected = 0;
        _yieldUntil = 0;
        return false;
    }

    public bool CanAttempt(long now, bool busy, bool ready) =>
        !busy && ready && now >= _yieldUntil && _target != 0 && now < _until && now >= _nextAttempt;
    public bool Attempted(long now, bool accepted)
    {
        _nextAttempt = now + (accepted ? 500 : 150);
        _rejected = accepted ? 0 : _rejected + 1;
        // Let the rotation recover if native readiness and actual dispatch disagree.
        if (_rejected < 3) return true;
        _rejected = 0;
        _yieldUntil = now + 1000;
        return false;
    }

    // Only BLM offensive PvE spells. Keep items, defensive actions, movement and MP recovery available.
    public static bool CompetesWithScathe(uint id) => id is
        141 or 142 or 144 or 147 or 152 or 153 or 154 or 159 or 162 or
        3576 or 3577 or 7420 or 7422 or 7447 or 16505 or 16507 or
        25793 or 25794 or 25795 or 25797 or 36986 or 36987 or 36989;
}
