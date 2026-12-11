using System;
using System.Numerics;
using Imperium.Core.Numerics;

namespace Imperium.Core.Tests.Numerics;

public class MoneyTests
{
    [Fact]
    public void Constants()
    {
        Assert.Equal(1000L, Money.Scale);
        Assert.Equal(0L, Money.Zero.Milli);
        Assert.Equal(default, Money.Zero);
        Assert.Equal(5000L, Money.FromUnits(5).Milli);
        Assert.Equal(-5000L, Money.FromUnits(-5).Milli);
    }

    [Fact]
    public void FromUnits_Overflow_Throws()
    {
        Assert.Throws<OverflowException>(() => Money.FromUnits(long.MaxValue));
        Assert.Throws<OverflowException>(() => Money.FromUnits(long.MinValue));
        Assert.Equal(long.MaxValue / 1000 * 1000, Money.FromUnits(long.MaxValue / 1000).Milli);
    }

    [Fact]
    public void AddSubtractNegate_MatchBigIntegerOrOverflow()
    {
        foreach (long a in TestData.Longs(20, 100))
        foreach (long b in TestData.EdgeLongs)
        {
            var ma = new Money(a);
            var mb = new Money(b);
            BigInteger sum = (BigInteger)a + b;
            BigInteger diff = (BigInteger)a - b;
            if (TestData.FitsLong(sum)) Assert.Equal((long)sum, (ma + mb).Milli); else Assert.Throws<OverflowException>(() => ma + mb);
            if (TestData.FitsLong(diff)) Assert.Equal((long)diff, (ma - mb).Milli); else Assert.Throws<OverflowException>(() => ma - mb);
        }
        Assert.Throws<OverflowException>(() => -new Money(long.MinValue));
        Assert.Equal(-7L, (-new Money(7)).Milli);
    }

    [Fact]
    public void MulRatio_MatchesBigIntegerTruncatedTowardZero_OrOverflows()
    {
        foreach (long m in TestData.Longs(21, 60))
        foreach (long n in TestData.Longs(22, 6))
        foreach (long d in TestData.Longs(23, 6))
        {
            var money = new Money(m);
            if (d == 0)
            {
                Assert.Throws<DivideByZeroException>(() => money.MulRatio(n, d));
                continue;
            }
            BigInteger expected = BigInteger.Divide((BigInteger)m * n, d);
            if (TestData.FitsLong(expected)) Assert.Equal((long)expected, money.MulRatio(n, d).Milli);
            else Assert.Throws<OverflowException>(() => money.MulRatio(n, d));
        }
    }

    [Theory]
    [InlineData(1000L, 1L, 3L, 333L)]
    [InlineData(-1000L, 1L, 3L, -333L)]
    [InlineData(1000L, -1L, 3L, -333L)]
    [InlineData(1000L, 1L, -3L, -333L)]
    [InlineData(1L, 1L, 2L, 0L)]
    [InlineData(-1L, 1L, 2L, 0L)]
    [InlineData(5L, 1L, 2L, 2L)]
    [InlineData(-5L, 1L, 2L, -2L)]
    public void MulRatio_CurrentRounding_IsTruncationTowardZero(long milli, long n, long d, long expected)
    {
        Assert.Equal(expected, new Money(milli).MulRatio(n, d).Milli);
    }

    [Fact]
    public void MulRatio_IntermediateProductDoesNotOverflow()
    {
        Assert.Equal(long.MaxValue, new Money(long.MaxValue).MulRatio(long.MaxValue, long.MaxValue).Milli);
        Assert.Equal(long.MinValue, new Money(long.MinValue).MulRatio(long.MaxValue, long.MaxValue).Milli);
    }

    [Fact]
    public void Times_Fixed_MatchesBigIntegerTruncatedTowardZero_OrOverflows()
    {
        foreach (long m in TestData.Longs(24, 60))
        foreach (long f in TestData.Longs(25, 10))
        {
            BigInteger expected = BigInteger.Divide((BigInteger)m * f, Fixed.OneRaw);
            var money = new Money(m);
            var factor = new Fixed(f);
            if (TestData.FitsLong(expected)) Assert.Equal((long)expected, money.Times(factor).Milli);
            else Assert.Throws<OverflowException>(() => money.Times(factor));
        }
        Assert.Equal(new Money(5000), new Money(10000).Times(Fixed.FromRatio(1, 2)));
        Assert.Equal(new Money(10000), new Money(10000).Times(Fixed.One));
        Assert.Equal(Money.Zero, new Money(10000).Times(Fixed.Zero));
    }

    [Fact]
    public void Comparison_Operators()
    {
        foreach (long a in TestData.EdgeLongs)
        foreach (long b in TestData.EdgeLongs)
        {
            var ma = new Money(a);
            var mb = new Money(b);
            Assert.Equal(a < b, ma < mb);
            Assert.Equal(a > b, ma > mb);
            Assert.Equal(a <= b, ma <= mb);
            Assert.Equal(a >= b, ma >= mb);
            Assert.Equal(a.CompareTo(b), ma.CompareTo(mb));
        }
    }

    [Theory]
    [InlineData(0L, "0.000")]
    [InlineData(1L, "0.001")]
    [InlineData(-1L, "-0.001")]
    [InlineData(1000L, "1.000")]
    [InlineData(-1234567L, "-1234.567")]
    [InlineData(long.MaxValue, "9223372036854775.807")]
    public void ToString_KnownValues(long milli, string expected)
    {
        Assert.Equal(expected, new Money(milli).ToString());
    }

    /// <summary>Confirmed defect D-01: Math.Abs(long.MinValue) throws, so ToString fails for the minimum value.</summary>
    [Fact]
    public void ToString_MinValue_DoesNotThrow()
    {
        Assert.Equal("-9223372036854775.808", new Money(long.MinValue).ToString());
    }

    [Fact]
    public void Split_ConservesTotal_ForPositiveAndNegativeTotals()
    {
        var parts = new Money[3];
        Money.Split(new Money(100), new long[] { 1, 1, 1 }, parts);
        Assert.Equal(new[] { new Money(34), new Money(33), new Money(33) }, parts);
        Assert.Equal(100L, parts[0].Milli + parts[1].Milli + parts[2].Milli);

        Money.Split(new Money(-100), new long[] { 1, 1, 1 }, parts);
        Assert.Equal(new[] { new Money(-34), new Money(-33), new Money(-33) }, parts);
    }

    /// <summary>Confirmed defect D-02: mismatched part/weight lengths were not validated (IndexOutOfRange or silent partial fill).</summary>
    [Fact]
    public void Split_MismatchedLengths_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Money.Split(new Money(100), new long[] { 1, 1, 1 }, new Money[2]));
        Assert.Throws<ArgumentException>(() => Money.Split(new Money(100), new long[] { 1, 1 }, new Money[3]));
    }

    [Fact]
    public void Split_InvalidWeights_Throw()
    {
        Assert.Throws<ArgumentException>(() => Money.Split(new Money(1), new long[] { 0, 0 }, new Money[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Money.Split(new Money(1), new long[] { 1, -1 }, new Money[2]));
    }

    [Fact]
    public void Split_LargeWeightCount_ConservesTotal()
    {
        var weights = new long[100];
        for (int i = 0; i < weights.Length; i++) weights[i] = i + 1;
        var parts = new Money[100];
        Money.Split(new Money(999_999), weights, parts);
        long sum = 0;
        foreach (Money p in parts) sum += p.Milli;
        Assert.Equal(999_999L, sum);
    }

    [Fact]
    public void Money_And_Quantity_AreDistinctTypes_WithSameScale()
    {
        Assert.Equal(Money.Scale, Quantity.Scale);
        Assert.NotEqual(typeof(Money), typeof(Quantity));
    }
}
