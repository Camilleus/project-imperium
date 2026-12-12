using System;
using System.Numerics;
using Imperium.Core.Numerics;

namespace Imperium.Core.Tests.Numerics;

public class FixedTests
{
    private static readonly BigInteger One = Fixed.OneRaw;

    [Fact]
    public void Constants_AreQ32_32()
    {
        Assert.Equal(32, Fixed.FractionBits);
        Assert.Equal(4294967296L, Fixed.OneRaw);
        Assert.Equal(Fixed.OneRaw, Fixed.One.Raw);
        Assert.Equal(0L, Fixed.Zero.Raw);
        Assert.Equal(long.MaxValue, Fixed.MaxValue.Raw);
        Assert.Equal(long.MinValue, Fixed.MinValue.Raw);
        Assert.Equal(default, Fixed.Zero);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void FromInt_RoundTripsThroughBothConversions(int value)
    {
        Fixed f = Fixed.FromInt(value);
        Assert.Equal((long)value << 32, f.Raw);
        Assert.Equal(value, f.ToIntTruncated());
        Assert.Equal(value, f.ToIntFloor());
    }

    [Theory]
    [InlineData(1L, 0, 0)]
    [InlineData(-1L, 0, -1)]
    [InlineData(3L << 31, 1, 1)]
    [InlineData(-(3L << 31), -1, -2)]
    [InlineData((1L << 32) - 1, 0, 0)]
    [InlineData(-(1L << 32) + 1, 0, -1)]
    public void ToIntTruncated_RoundsTowardZero_ToIntFloor_RoundsTowardNegativeInfinity(long raw, int truncated, int floor)
    {
        var f = new Fixed(raw);
        Assert.Equal(truncated, f.ToIntTruncated());
        Assert.Equal(floor, f.ToIntFloor());
    }

    [Fact]
    public void ToInt_ExtremeValues_FitIntExactly()
    {
        Assert.Equal(int.MaxValue, Fixed.MaxValue.ToIntTruncated());
        Assert.Equal(int.MaxValue, Fixed.MaxValue.ToIntFloor());
        Assert.Equal(int.MinValue, Fixed.MinValue.ToIntTruncated());
        Assert.Equal(int.MinValue, Fixed.MinValue.ToIntFloor());
    }

    [Fact]
    public void Addition_MatchesBigIntegerOrOverflows()
    {
        foreach (long a in TestData.Longs(1, 200))
        foreach (long b in TestData.EdgeLongs)
        {
            BigInteger expected = (BigInteger)a + b;
            var fa = new Fixed(a);
            var fb = new Fixed(b);
            if (TestData.FitsLong(expected))
            {
                Assert.Equal((long)expected, (fa + fb).Raw);
            }
            else
            {
                Assert.Throws<OverflowException>(() => fa + fb);
            }
        }
    }

    [Fact]
    public void Subtraction_MatchesBigIntegerOrOverflows()
    {
        foreach (long a in TestData.Longs(2, 200))
        foreach (long b in TestData.EdgeLongs)
        {
            BigInteger expected = (BigInteger)a - b;
            var fa = new Fixed(a);
            var fb = new Fixed(b);
            if (TestData.FitsLong(expected))
            {
                Assert.Equal((long)expected, (fa - fb).Raw);
            }
            else
            {
                Assert.Throws<OverflowException>(() => fa - fb);
            }
        }
    }

    [Fact]
    public void Negation_OfMinValue_Overflows_OtherwiseExact()
    {
        Assert.Throws<OverflowException>(() => -Fixed.MinValue);
        Assert.Equal(-long.MaxValue, (-Fixed.MaxValue).Raw);
        Assert.Equal(0L, (-Fixed.Zero).Raw);
    }

    [Fact]
    public void Abs_OfMinValue_Overflows_OtherwiseExact()
    {
        Assert.Throws<OverflowException>(() => Fixed.MinValue.Abs());
        Assert.Equal(long.MaxValue, new Fixed(-long.MaxValue).Abs().Raw);
        Assert.Equal(5L, new Fixed(-5).Abs().Raw);
        Assert.Equal(5L, new Fixed(5).Abs().Raw);
    }

    [Fact]
    public void Multiplication_MatchesBigIntegerTruncatedTowardZero_OrOverflows()
    {
        foreach (long a in TestData.Longs(3, 150))
        foreach (long b in TestData.Longs(4, 20))
        {
            BigInteger expected = BigInteger.Divide((BigInteger)a * b, One);
            var fa = new Fixed(a);
            var fb = new Fixed(b);
            if (TestData.FitsLong(expected))
            {
                Assert.Equal((long)expected, (fa * fb).Raw);
            }
            else
            {
                Assert.Throws<OverflowException>(() => fa * fb);
            }
        }
    }

    [Fact]
    public void Multiplication_Identities()
    {
        foreach (long raw in TestData.Longs(5, 100))
        {
            var f = new Fixed(raw);
            Assert.Equal(f, f * Fixed.One);
            Assert.Equal(f, Fixed.One * f);
            Assert.Equal(Fixed.Zero, f * Fixed.Zero);
        }
    }

    [Fact]
    public void Multiplication_IsCommutative()
    {
        foreach (long a in TestData.Longs(6, 60))
        foreach (long b in TestData.Longs(7, 10))
        {
            var fa = new Fixed(a);
            var fb = new Fixed(b);
            Fixed? ab = TryMul(fa, fb);
            Fixed? ba = TryMul(fb, fa);
            Assert.Equal(ab, ba);
        }
    }

    private static Fixed? TryMul(Fixed a, Fixed b)
    {
        try { return a * b; }
        catch (OverflowException) { return null; }
    }

    [Fact]
    public void Multiplication_PrecisionLoss_TruncatesTowardZero_NotFloor()
    {
        var tiny = new Fixed(1);
        var half = new Fixed(Fixed.OneRaw / 2);
        Assert.Equal(0L, (tiny * half).Raw);
        Assert.Equal(0L, (new Fixed(-1) * half).Raw);
        Assert.Equal(0L, (new Fixed(-1) * new Fixed(-1)).Raw);
        Assert.Equal(-1L, (new Fixed(-3) * half).Raw);
        Assert.Equal(1L, (new Fixed(3) * half).Raw);
    }

    [Fact]
    public void Multiplication_MaxTimesOne_IsMax_MaxTimesTwo_Overflows()
    {
        Assert.Equal(Fixed.MaxValue, Fixed.MaxValue * Fixed.One);
        Assert.Equal(Fixed.MinValue, Fixed.MinValue * Fixed.One);
        Assert.Throws<OverflowException>(() => Fixed.MaxValue * Fixed.FromInt(2));
        Assert.Throws<OverflowException>(() => Fixed.MinValue * Fixed.FromInt(-1));
    }

    [Fact]
    public void Division_MatchesBigIntegerTruncatedTowardZero_OrOverflows()
    {
        foreach (long a in TestData.Longs(8, 150))
        foreach (long b in TestData.Longs(9, 20))
        {
            if (b == 0) continue;
            BigInteger expected = BigInteger.Divide((BigInteger)a << 32, b);
            var fa = new Fixed(a);
            var fb = new Fixed(b);
            if (TestData.FitsLong(expected))
            {
                Assert.Equal((long)expected, (fa / fb).Raw);
            }
            else
            {
                Assert.Throws<OverflowException>(() => fa / fb);
            }
        }
    }

    [Fact]
    public void Division_ByZero_Throws()
    {
        Assert.Throws<DivideByZeroException>(() => Fixed.One / Fixed.Zero);
        Assert.Throws<DivideByZeroException>(() => Fixed.Zero / Fixed.Zero);
        Assert.Throws<DivideByZeroException>(() => Fixed.MinValue / Fixed.Zero);
    }

    [Fact]
    public void Division_MinValueByMinusOne_Overflows()
    {
        Assert.Throws<OverflowException>(() => Fixed.MinValue / Fixed.FromInt(-1));
    }

    [Fact]
    public void FromRatio_MatchesBigInteger_AndRejectsZeroDenominator()
    {
        foreach (long n in TestData.Longs(10, 80))
        foreach (long d in TestData.Longs(11, 10))
        {
            if (d == 0)
            {
                Assert.Throws<DivideByZeroException>(() => Fixed.FromRatio(n, d));
                continue;
            }
            BigInteger expected = BigInteger.Divide((BigInteger)n << 32, d);
            if (TestData.FitsLong(expected))
            {
                Assert.Equal((long)expected, Fixed.FromRatio(n, d).Raw);
            }
            else
            {
                Assert.Throws<OverflowException>(() => Fixed.FromRatio(n, d));
            }
        }
    }

    [Theory]
    [InlineData(1, 2, 2147483648L)]
    [InlineData(-1, 2, -2147483648L)]
    [InlineData(1, -2, -2147483648L)]
    [InlineData(1, 3, 1431655765L)]
    [InlineData(-1, 3, -1431655765L)]
    [InlineData(2, 3, 2863311530L)]
    public void FromRatio_KnownValues_TruncateTowardZero(long n, long d, long raw)
    {
        Assert.Equal(raw, Fixed.FromRatio(n, d).Raw);
    }

    [Fact]
    public void Comparison_Operators_AgreeWithRaw()
    {
        foreach (long a in TestData.EdgeLongs)
        foreach (long b in TestData.EdgeLongs)
        {
            var fa = new Fixed(a);
            var fb = new Fixed(b);
            Assert.Equal(a < b, fa < fb);
            Assert.Equal(a > b, fa > fb);
            Assert.Equal(a <= b, fa <= fb);
            Assert.Equal(a >= b, fa >= fb);
            Assert.Equal(a.CompareTo(b), fa.CompareTo(fb));
            Assert.Equal(a == b, fa == fb);
            Assert.Equal(a < b ? fa : fb, Fixed.Min(fa, fb));
            Assert.Equal(a > b ? fa : fb, Fixed.Max(fa, fb));
        }
    }

    [Fact]
    public void Clamp_BehavesAndRejectsInvertedBounds()
    {
        Fixed lo = Fixed.FromInt(-2);
        Fixed hi = Fixed.FromInt(5);
        Assert.Equal(lo, Fixed.Clamp(Fixed.FromInt(-9), lo, hi));
        Assert.Equal(hi, Fixed.Clamp(Fixed.FromInt(9), lo, hi));
        Assert.Equal(Fixed.One, Fixed.Clamp(Fixed.One, lo, hi));
        Assert.Equal(lo, Fixed.Clamp(Fixed.MinValue, lo, hi));
        Assert.Equal(Fixed.One, Fixed.Clamp(Fixed.One, Fixed.One, Fixed.One));
        Assert.Throws<ArgumentException>(() => Fixed.Clamp(Fixed.One, hi, lo));
    }

    [Fact]
    public void Sqrt_IsFloorOfRealRoot_MatchesBigIntegerOracle()
    {
        foreach (long raw in TestData.Longs(12, 300))
        {
            if (raw < 0) continue;
            BigInteger expected = TestData.ISqrt((BigInteger)raw << 32);
            Assert.Equal((long)expected, new Fixed(raw).Sqrt().Raw);
        }
    }

    [Fact]
    public void Sqrt_PerfectSquares_AreExact()
    {
        Assert.Equal(Fixed.Zero, Fixed.Zero.Sqrt());
        Assert.Equal(Fixed.One, Fixed.One.Sqrt());
        Assert.Equal(Fixed.FromInt(3), Fixed.FromInt(9).Sqrt());
        Assert.Equal(Fixed.FromInt(46340), Fixed.FromInt(46340 * 46340).Sqrt());
        Assert.Equal(new Fixed(Fixed.OneRaw / 2), new Fixed(Fixed.OneRaw / 4).Sqrt());
    }

    [Fact]
    public void Sqrt_MaxValue_DoesNotOverflow_AndIsMaximalFloor()
    {
        Fixed root = Fixed.MaxValue.Sqrt();
        BigInteger target = (BigInteger)long.MaxValue << 32;
        BigInteger r = root.Raw;
        Assert.True(r * r <= target);
        Assert.True((r + 1) * (r + 1) > target);
    }

    [Fact]
    public void Sqrt_Negative_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Fixed(-1).Sqrt());
        Assert.Throws<ArgumentOutOfRangeException>(() => Fixed.MinValue.Sqrt());
    }

    [Fact]
    public void Sqrt_IsMonotonic()
    {
        long previous = -1;
        for (long raw = 0; raw < 20_000; raw += 7)
        {
            long root = new Fixed(raw).Sqrt().Raw;
            Assert.True(root >= previous);
            previous = root;
        }
    }

    [Theory]
    [InlineData(0L, "0.000000")]
    [InlineData(1L << 32, "1.000000")]
    [InlineData(-(1L << 32), "-1.000000")]
    [InlineData(1L << 31, "0.500000")]
    [InlineData(1L, "0.000000")]
    [InlineData(-1L, "-0.000000")]
    [InlineData(long.MaxValue, "2147483647.999999")]
    [InlineData(long.MinValue, "-2147483648.000000")]
    public void ToString_KnownValues(long raw, string expected)
    {
        Assert.Equal(expected, new Fixed(raw).ToString());
    }

    [Fact]
    public void ToString_MatchesBigIntegerOracle()
    {
        foreach (long raw in TestData.Longs(13, 200))
        {
            BigInteger magnitude = BigInteger.Abs(raw);
            BigInteger whole = magnitude >> 32;
            BigInteger micro = ((magnitude & (One - 1)) * 1_000_000) >> 32;
            string expected = (raw < 0 ? "-" : "") + whole + "." + micro.ToString().PadLeft(6, '0');
            Assert.Equal(expected, new Fixed(raw).ToString());
        }
    }

    [Fact]
    public void Arithmetic_IsDeterministicAcrossRepeatedRuns()
    {
        Fixed Run()
        {
            Fixed acc = Fixed.One;
            for (int i = 1; i <= 500; i++)
            {
                acc = acc * Fixed.FromRatio(1000 + i, 1000) / Fixed.FromRatio(999 + i, 1000);
                acc += Fixed.FromRatio(i, 7);
                acc = Fixed.Clamp(acc, Fixed.FromInt(-1000), Fixed.FromInt(1000));
            }
            return acc;
        }
        Assert.Equal(Run(), Run());
    }
}
