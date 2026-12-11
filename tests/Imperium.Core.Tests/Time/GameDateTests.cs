using System;
using System.Numerics;
using Imperium.Core.Time;

namespace Imperium.Core.Tests.Time;

public class GameDateTests
{
    private static BigInteger FloorDiv(BigInteger a, BigInteger b)
    {
        BigInteger q = BigInteger.DivRem(a, b, out BigInteger r);
        return r.Sign < 0 ? q - 1 : q;
    }

    [Fact]
    public void Calendar_Is12MonthsOf30Days()
    {
        Assert.Equal(30, GameDate.DaysPerMonth);
        Assert.Equal(12, GameDate.MonthsPerYear);
        Assert.Equal(360, GameDate.DaysPerYear);
    }

    [Theory]
    [InlineData(0L, 0L, 1, 1)]
    [InlineData(29L, 0L, 1, 30)]
    [InlineData(30L, 0L, 2, 1)]
    [InlineData(359L, 0L, 12, 30)]
    [InlineData(360L, 1L, 1, 1)]
    [InlineData(-1L, -1L, 12, 30)]
    [InlineData(-30L, -1L, 12, 1)]
    [InlineData(-360L, -1L, 1, 1)]
    [InlineData(-361L, -2L, 12, 30)]
    public void Decomposition_KnownDates(long totalDays, long year, int month, int day)
    {
        var d = new GameDate(totalDays);
        Assert.Equal(year, d.Year);
        Assert.Equal(month, d.Month);
        Assert.Equal(day, d.Day);
    }

    [Fact]
    public void FromAndDecompose_RoundTrip_AcrossWideRange()
    {
        for (long year = -50; year <= 50; year++)
        for (int month = 1; month <= 12; month++)
        for (int day = 1; day <= 30; day++)
        {
            GameDate d = GameDate.From(year, month, day);
            Assert.Equal(year, d.Year);
            Assert.Equal(month, d.Month);
            Assert.Equal(day, d.Day);
        }
    }

    /// <summary>Confirmed defect D-03: the old FloorDiv negated the dividend and overflowed for TotalDays below long.MinValue + 360.</summary>
    [Fact]
    public void Decomposition_MatchesBigIntegerFloorOracle_IncludingExtremes()
    {
        foreach (long total in TestData.Longs(30, 300))
        {
            var d = new GameDate(total);
            BigInteger year = FloorDiv(total, 360);
            BigInteger dayOfYear = (BigInteger)total - year * 360;
            Assert.Equal((long)year, d.Year);
            Assert.Equal((int)(dayOfYear / 30) + 1, d.Month);
            Assert.Equal((int)(dayOfYear % 30) + 1, d.Day);
        }
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(0, 13, 1)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 1, 31)]
    [InlineData(0, -1, 1)]
    [InlineData(0, int.MinValue, 1)]
    [InlineData(0, 1, int.MaxValue)]
    public void From_InvalidMonthOrDay_Throws(long year, int month, int day)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameDate.From(year, month, day));
    }

    [Theory]
    [InlineData(0, 1, 1, 0L)]
    [InlineData(0, 12, 30, 359L)]
    [InlineData(1, 1, 1, 360L)]
    [InlineData(-1, 12, 30, -1L)]
    public void From_BoundaryMonthAndDay_Accepted(long year, int month, int day, long totalDays)
    {
        Assert.Equal(totalDays, GameDate.From(year, month, day).TotalDays);
    }

    [Fact]
    public void From_YearOverflow_Throws()
    {
        Assert.Throws<OverflowException>(() => GameDate.From(long.MaxValue, 1, 1));
        Assert.Throws<OverflowException>(() => GameDate.From(long.MinValue, 1, 1));
    }

    [Fact]
    public void AddDays_CrossesMonthAndYearBoundaries()
    {
        Assert.Equal(GameDate.From(0, 2, 1), GameDate.From(0, 1, 30).AddDays(1));
        Assert.Equal(GameDate.From(1, 1, 1), GameDate.From(0, 12, 30).AddDays(1));
        Assert.Equal(GameDate.From(-1, 12, 30), GameDate.From(0, 1, 1).AddDays(-1));
        Assert.Equal(GameDate.From(3, 5, 7), GameDate.From(0, 1, 1).AddDays(3 * 360 + 4 * 30 + 6));
    }

    [Fact]
    public void AddDays_Overflow_Throws()
    {
        Assert.Throws<OverflowException>(() => new GameDate(long.MaxValue).AddDays(1));
        Assert.Throws<OverflowException>(() => new GameDate(long.MinValue).AddDays(-1));
    }

    [Fact]
    public void Ordering_FollowsTotalDays()
    {
        GameDate a = GameDate.From(1, 1, 1);
        GameDate b = GameDate.From(1, 1, 2);
        Assert.True(a.CompareTo(b) < 0);
        Assert.True(b.CompareTo(a) > 0);
        Assert.Equal(0, a.CompareTo(GameDate.From(1, 1, 1)));
    }

    [Theory]
    [InlineData(0L, "0-01-01")]
    [InlineData(359L, "0-12-30")]
    [InlineData(360L * 1450 + 31, "1450-02-02")]
    [InlineData(-1L, "-1-12-30")]
    public void ToString_IsIsoLikeAndInvariant(long totalDays, string expected)
    {
        Assert.Equal(expected, new GameDate(totalDays).ToString());
    }
}
