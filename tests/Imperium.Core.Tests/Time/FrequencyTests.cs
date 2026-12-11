using System;
using System.Linq;
using Imperium.Core.Time;

namespace Imperium.Core.Tests.Time;

public class FrequencyTests
{
    [Theory]
    [InlineData(Tier.Daily, 1)]
    [InlineData(Tier.Weekly, 7)]
    [InlineData(Tier.Monthly, 30)]
    [InlineData(Tier.Quarterly, 90)]
    [InlineData(Tier.Yearly, 360)]
    [InlineData(Tier.Decadal, 3600)]
    public void PeriodDays_AreFixedByContract(Tier tier, int days)
    {
        Assert.Equal(days, Frequency.PeriodDays(tier));
    }

    [Fact]
    public void InvalidTier_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Frequency.PeriodDays((Tier)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => Frequency.IsDue((Tier)99, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Frequency.DeltaDays((Tier)(-1)));
    }

    [Fact]
    public void EveryEntity_RunsExactlyOncePerPeriod_InAnyWindow()
    {
        foreach (Tier tier in Enum.GetValues<Tier>())
        {
            int period = Frequency.PeriodDays(tier);
            foreach (int entity in new[] { 1, 2, 7, 29, 30, 31, 359, 360, 1000, int.MaxValue })
            foreach (long start in new long[] { 0, 1, 17, 12345, 1_000_000_007 })
            {
                int due = 0;
                for (long t = start; t < start + period; t++) if (Frequency.IsDue(tier, t, entity)) due++;
                Assert.Equal(1, due);
            }
        }
    }

    [Fact]
    public void Staggering_SpreadsEntitiesEvenly_AcrossTicks()
    {
        const int entities = 3000;
        int period = Frequency.PeriodDays(Tier.Monthly);
        var perTick = new int[period];
        for (int tick = 0; tick < period; tick++)
        for (int e = 1; e <= entities; e++)
        {
            if (Frequency.IsDue(Tier.Monthly, tick, e)) perTick[tick]++;
        }
        Assert.All(perTick, c => Assert.Equal(entities / period, c));
    }

    [Fact]
    public void Daily_IsAlwaysDue()
    {
        for (long t = 0; t < 100; t++) Assert.True(Frequency.IsDue(Tier.Daily, t, 12345));
    }

    [Fact]
    public void DueTicks_AreSpacedExactlyOnePeriodApart()
    {
        foreach (Tier tier in Enum.GetValues<Tier>())
        {
            int period = Frequency.PeriodDays(tier);
            long[] due = Enumerable.Range(0, period * 4).Select(t => (long)t).Where(t => Frequency.IsDue(tier, t, 13)).ToArray();
            Assert.Equal(4, due.Length);
            for (int i = 1; i < due.Length; i++) Assert.Equal(period, due[i] - due[i - 1]);
        }
    }

    /// <summary>Open decision #3: negative ticks never match a non-negative remainder, so entities are never due. Pinned, not endorsed.</summary>
    [Fact]
    public void NegativeTick_IsNeverDue_CurrentBehavior()
    {
        for (long t = -400; t < 0; t++) Assert.False(Frequency.IsDue(Tier.Monthly, t, 5));
    }

    /// <summary>
    /// Open decision #3 (Frequency.DeltaDays semantics): XML doc promises "except at the first run" but the API is stateless,
    /// so it always returns the full period. Pinned to expose the doc/behavior mismatch.
    /// </summary>
    [Theory]
    [InlineData(Tier.Daily)]
    [InlineData(Tier.Weekly)]
    [InlineData(Tier.Monthly)]
    [InlineData(Tier.Decadal)]
    public void DeltaDays_AlwaysFullPeriod_CurrentBehavior(Tier tier)
    {
        Assert.Equal(Frequency.PeriodDays(tier), Frequency.DeltaDays(tier));
    }

    [Fact]
    public void FirstRun_ElapsedDaysSinceTickZero_CanBeShorterThanDeltaDays()
    {
        int entity = 5;
        long first = Enumerable.Range(0, 30).First(t => Frequency.IsDue(Tier.Monthly, t, entity));
        Assert.Equal(5, first);
        Assert.True(first < Frequency.DeltaDays(Tier.Monthly));
    }
}
