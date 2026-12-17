namespace DeepDungeon.Fsd.Core;

public static class OrthosItemBudget
{
    public static bool AllowFortune(int floor, bool setup, bool passageOpen, bool fighting, bool attached) =>
        floor is > 0 and < 99 && floor % 10 != 0 && setup && !passageOpen && !fighting && !attached;

    public static bool AllowRaising(int floor, int stock, FarmingMode? mode) =>
        stock > 0 && (mode != FarmingMode.NormalSummit || floor >= 81 || stock >= 3);

    public static bool AllowStrength(int floor, int stock, bool open, bool overflow) =>
        stock > 0 && (floor == 99 || floor % 10 == 0 || overflow && stock == 3 ||
            !open && stock >= (floor < 81 ? 3 : 2));

    public static ProgressionItemDecision Choose(int floor, in ProgressionItemSnapshot s,
        bool allowRegenStorms = false)
    {
        bool spendFlight = s.NextFloorIsMob && s.Flight.Available && !s.Flight.Active &&
            (floor >= 95 || floor >= 91 && s.RemainingMobFloors <= s.Flight.Count + 1 ||
             floor >= 41 && s.Flight.Count >= 3);
        bool spendStrength = s.Strength.Available && !s.Strength.Active &&
            AllowStrength(floor, s.Strength.Count, s.PassageOpen, false);
        bool spendStorms = allowRegenStorms && !s.NoNaturalRecovery &&
            floor is >= 91 and <= 98 &&
            ProgressionItemPolicy.CanSpendOnCurrentFloor(s.PassageOpen, s.CurrentFloorItemUsed) &&
            s.Storms.Available &&
            (s.RemainingMobFloors <= s.Storms.Count || s.Storms.Count >= 3);
        var result = ProgressionItemPolicy.Decide(s with
        {
            Flight = s.Flight with { Available = spendFlight },
            Strength = s.Strength with { Available = spendStrength }
        });
        if (s.ProtectionRequested) return result;
        // Storms is useless on F99. Spend full-cap stock on 91-98 and dump remaining
        // stock once it covers all remaining mob floors before F99, without overriding Serenity.
        if (spendStorms && result.Item is ProgressionItem.None or ProgressionItem.Demiclone
            or ProgressionItem.Flight or ProgressionItem.Strength)
            return new(ProgressionItem.Storms, s.RemainingMobFloors <= s.Storms.Count
                ? "orthos-storms-before-99" : "orthos-storms-at-cap");
        if (result.Item != ProgressionItem.None) return result;
        if (floor is >= 61 and < 81 && !s.PassageOpen && !s.CurrentFloorItemUsed &&
            s.Pressure != ProgressionFloorPressure.None && s.Serenity is { Count: 3, Available: true })
            return new(ProgressionItem.Serenity, "orthos-serenity-at-cap");
        if (spendFlight) return new(ProgressionItem.Flight, "orthos-flight-at-cap");
        if (spendStrength) return new(ProgressionItem.Strength, "orthos-strength-at-cap");
        return result;
    }

    public static byte SurplusClone(int floor, OrthosDemiclones stock, bool open, bool restricted)
    {
        if (open || restricted || floor is < 1 or >= 99 || floor % 10 == 0) return 0;
        int count = stock.Unei + stock.Doga + stock.OnionKnight;
        if (count < (floor >= 95 ? 2 : 3)) return 0;
        // Only one demiclone takes effect on F99: reserve the single strongest (OnionKnight > Doga > Unei).
        var surplus = stock.OnionKnight > 0 ? stock with { OnionKnight = stock.OnionKnight - 1 } :
            stock.Doga > 0 ? stock with { Doga = stock.Doga - 1 } :
            stock with { Unei = stock.Unei - 1 };
        // Spend spare damage dealers first (Doga before OnionKnight); keep 1 emergency healer until F98.
        if (surplus.Doga > 0) return OrthosDemiclones.Caster;
        if (surplus.OnionKnight > 0) return OrthosDemiclones.Knight;
        return surplus.Unei > (floor < 98 ? 1 : 0) ? OrthosDemiclones.Healer : (byte)0;
    }
}

public sealed class OrthosStockObservation
{
    private OrthosDemiclones? _sample;
    private long _first, _changed;

    public bool Stable(OrthosDemiclones stock, long now)
    {
        if (_sample == null || now < _changed) _first = now;
        if (_sample != stock || now < _changed)
        {
            _sample = stock;
            _changed = now;
        }
        return now - _first >= 1000 && now - _changed >= 500;
    }
}
