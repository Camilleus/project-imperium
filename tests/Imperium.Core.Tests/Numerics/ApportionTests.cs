using System;
using System.Linq;
using System.Numerics;
using Imperium.Core.Numerics;
using Imperium.Core.Random;

namespace Imperium.Core.Tests.Numerics;

public class ApportionTests
{
    private static long[] Run(long total, params long[] weights)
    {
        var parts = new long[weights.Length];
        Apportion.Split(total, weights, parts);
        return parts;
    }

    /// <summary>Independent largest-remainder implementation on BigInteger (ties to lowest index).</summary>
    private static long[] Oracle(long total, long[] weights)
    {
        BigInteger sum = weights.Aggregate(BigInteger.Zero, (acc, w) => acc + w);
        BigInteger mag = BigInteger.Abs(total);
        var floors = new BigInteger[weights.Length];
        var rems = new BigInteger[weights.Length];
        for (int i = 0; i < weights.Length; i++)
        {
            BigInteger scaled = mag * weights[i];
            floors[i] = BigInteger.DivRem(scaled, sum, out rems[i]);
        }
        BigInteger left = mag - floors.Aggregate(BigInteger.Zero, (acc, f) => acc + f);
        foreach (int i in Enumerable.Range(0, weights.Length).OrderByDescending(i => rems[i]).ThenBy(i => i).Take((int)left))
        {
            floors[i]++;
        }
        return floors.Select(f => (long)(total < 0 ? -f : f)).ToArray();
    }

    [Theory]
    [InlineData(100, new long[] { 1, 1, 1 }, new long[] { 34, 33, 33 })]
    [InlineData(10, new long[] { 1, 1 }, new long[] { 5, 5 })]
    [InlineData(10, new long[] { 1, 2, 3 }, new long[] { 2, 3, 5 })]
    [InlineData(1, new long[] { 1, 1, 1 }, new long[] { 1, 0, 0 })]
    [InlineData(2, new long[] { 1, 1, 1 }, new long[] { 1, 1, 0 })]
    [InlineData(0, new long[] { 3, 4 }, new long[] { 0, 0 })]
    [InlineData(7, new long[] { 0, 5, 0 }, new long[] { 0, 7, 0 })]
    [InlineData(-100, new long[] { 1, 1, 1 }, new long[] { -34, -33, -33 })]
    [InlineData(5, new long[] { 7 }, new long[] { 5 })]
    public void Split_KnownCases(long total, long[] weights, long[] expected)
    {
        Assert.Equal(expected, Run(total, weights));
    }

    [Fact]
    public void Split_LargestRemainderGetsTheExtraUnit()
    {
        Assert.Equal(new long[] { 3, 4, 3 }, Run(10, 3, 4, 3).Select(x => x).ToArray());
        Assert.Equal(new long[] { 0, 1, 0 }, Run(1, 2, 3, 1));
    }

    [Fact]
    public void Split_TiesGoToLowestIndex()
    {
        Assert.Equal(new long[] { 1, 0, 0, 0 }, Run(1, 5, 5, 5, 5));
        Assert.Equal(new long[] { 1, 1, 0, 0 }, Run(2, 5, 5, 5, 5));
    }

    [Fact]
    public void Split_MatchesOracleAndInvariants_OnGeneratedInputs()
    {
        var rng = new Rng(2025);
        for (int iteration = 0; iteration < 3000; iteration++)
        {
            int n = 1 + rng.NextInt(12);
            var weights = new long[n];
            for (int i = 0; i < n; i++)
            {
                weights[i] = rng.NextInt(4) switch
                {
                    0 => 0,
                    1 => rng.NextInt(10),
                    2 => rng.NextInt(1_000_000),
                    _ => (long)(rng.NextUInt64() >> 1),
                };
            }
            if (weights.All(w => w == 0)) weights[rng.NextInt(n)] = 1;
            long total = rng.NextInt(5) switch
            {
                0 => 0,
                1 => rng.NextInt(1000) - 500,
                2 => (long)(rng.NextUInt64() >> 1),
                3 => -(long)(rng.NextUInt64() >> 1),
                _ => rng.NextInt(2) == 0 ? long.MaxValue : long.MinValue,
            };

            long[] parts = Run(total, weights);
            Assert.Equal(Oracle(total, weights), parts);
            Assert.Equal((BigInteger)total, parts.Aggregate(BigInteger.Zero, (acc, p) => acc + p));

            BigInteger wsum = weights.Aggregate(BigInteger.Zero, (acc, w) => acc + w);
            for (int i = 0; i < n; i++)
            {
                BigInteger exact = (BigInteger)total * weights[i];
                BigInteger diff = BigInteger.Abs(exact - (BigInteger)parts[i] * wsum);
                Assert.True(diff < wsum, "part must be within one unit of its exact share");
                if (weights[i] == 0) Assert.Equal(0, parts[i]);
                Assert.True(total < 0 ? parts[i] <= 0 : parts[i] >= 0);
            }
        }
    }

    [Fact]
    public void Split_IsAntisymmetric_ForNegatedTotal()
    {
        long[] w = { 3, 5, 7, 11, 0, 13 };
        for (long total = 0; total < 200; total++)
        {
            long[] pos = Run(total, w);
            long[] neg = Run(-total, w);
            Assert.Equal(pos.Select(p => -p).ToArray(), neg);
        }
    }

    [Fact]
    public void Split_IsDeterministic()
    {
        long[] w = { 17, 3, 29, 3, 17 };
        Assert.Equal(Run(123456789, w), Run(123456789, w));
    }

    [Fact]
    public void Split_ExtremeTotals_SumExactly()
    {
        foreach (long total in new[] { long.MaxValue, long.MinValue, long.MinValue + 1 })
        {
            foreach (long[] w in new[] { new long[] { 1 }, new long[] { 1, 1 }, new long[] { 1, 2, 3 }, new long[] { long.MaxValue, long.MaxValue }, new long[] { 0, 1 } })
            {
                long[] parts = Run(total, w);
                Assert.Equal((BigInteger)total, parts.Aggregate(BigInteger.Zero, (acc, p) => acc + p));
                Assert.Equal(Oracle(total, w), parts);
            }
        }
    }

    [Fact]
    public void Split_MoreThanSixtyFourWeights_UsesHeapPathCorrectly()
    {
        long[] w = Enumerable.Range(1, 200).Select(i => (long)i).ToArray();
        long[] parts = Run(1_000_003, w);
        Assert.Equal(Oracle(1_000_003, w), parts);
        Assert.Equal(1_000_003L, parts.Sum());
    }

    [Fact]
    public void Split_InvalidInput_Throws()
    {
        Assert.Throws<ArgumentException>(() => Apportion.Split(1, new long[] { 1, 1 }, new long[1]));
        Assert.Throws<ArgumentException>(() => Apportion.Split(1, new long[] { 1 }, new long[2]));
        Assert.Throws<ArgumentException>(() => Apportion.Split(1, ReadOnlySpan<long>.Empty, Span<long>.Empty));
        Assert.Throws<ArgumentException>(() => Apportion.Split(1, new long[] { 0, 0 }, new long[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Apportion.Split(1, new long[] { 1, -1 }, new long[2]));
    }
}
