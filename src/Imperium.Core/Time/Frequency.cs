using System;

namespace Imperium.Core.Time;

public enum Tier
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
    Quarterly = 3,
    Yearly = 4,
    Decadal = 5,
}

public static class Frequency
{
    public static int PeriodDays(Tier tier) => tier switch
    {
        Tier.Daily => 1,
        Tier.Weekly => 7,
        Tier.Monthly => GameDate.DaysPerMonth,
        Tier.Quarterly => GameDate.DaysPerMonth * 3,
        Tier.Yearly => GameDate.DaysPerYear,
        Tier.Decadal => GameDate.DaysPerYear * 10,
        _ => throw new ArgumentOutOfRangeException(nameof(tier)),
    };

    /// <summary>
    /// Staggering: an entity is processed on the tick where tick mod period equals its id mod period,
    /// so every entity runs exactly once per period and the load is spread evenly across ticks.
    /// </summary>
    public static bool IsDue(Tier tier, long tick, int entityId)
    {
        int period = PeriodDays(tier);
        return tick % period == entityId % period;
    }

    /// <summary>Days elapsed since the entity was last processed (a full period, except at the first run).</summary>
    public static int DeltaDays(Tier tier) => PeriodDays(tier);
}
