using System;
using System.Collections.Generic;
using System.Numerics;
using Imperium.Core.Numerics;
using Imperium.Core.Random;

namespace Imperium.Core.Tests.Random;

/// <summary>Reference vectors come from tools/reference/rng_reference.py (independent Python implementation).</summary>
public class RngTests
{
    private static ulong[] Take(Rng rng, int count)
    {
        var values = new ulong[count];
        for (int i = 0; i < count; i++) values[i] = rng.NextUInt64();
        return values;
    }

    public static TheoryData<ulong, ulong[]> SplitMix64Vectors => new()
    {
        { 0UL, new[] { 0xe220a8397b1dcdafUL, 0x6e789e6aa1b965f4UL, 0x06c45d188009454fUL, 0xf88bb8a8724c81ecUL } },
        { 1UL, new[] { 0x910a2dec89025cc1UL, 0xbeeb8da1658eec67UL, 0xf893a2eefb32555eUL, 0x71c18690ee42c90bUL } },
        { 0x123456789ABCDEF0UL, new[] { 0x161922c645ce50e8UL, 0xad760cafa1697b60UL, 0x3501ff44902ca50dUL, 0x417cb9a826d831dfUL } },
        { ulong.MaxValue, new[] { 0xe4d971771b652c20UL, 0xe99ff867dbf682c9UL, 0x382ff84cb27281e9UL, 0x6d1db36ccba982d2UL } },
    };

    [Theory]
    [MemberData(nameof(SplitMix64Vectors))]
    public void NextUInt64_MatchesPublishedSplitMix64Vectors(ulong seed, ulong[] expected)
    {
        Assert.Equal(expected, Take(new Rng(seed), expected.Length));
    }

    [Fact]
    public void NextUInt64_MatchesBigIntegerReferenceOverLongSequence()
    {
        BigInteger mod = BigInteger.One << 64;
        BigInteger state = 12345;
        BigInteger gamma = 0x9E3779B97F4A7C15UL;
        var rng = new Rng(12345);
        for (int i = 0; i < 10_000; i++)
        {
            state = (state + gamma) % mod;
            BigInteger z = state;
            z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL) % mod;
            z = ((z ^ (z >> 27)) * 0x94D049BB133111EBUL) % mod;
            z ^= z >> 31;
            Assert.Equal((ulong)z, rng.NextUInt64());
        }
    }

    [Fact]
    public void SameSeed_ProducesIdenticalStreams()
    {
        Assert.Equal(Take(new Rng(99), 100), Take(new Rng(99), 100));
    }

    [Fact]
    public void DifferentSeeds_ProduceDifferentStreams()
    {
        Assert.NotEqual(Take(new Rng(1), 8), Take(new Rng(2), 8));
    }

    [Fact]
    public void CopyingStruct_ForksTheStream()
    {
        var original = new Rng(5);
        original.NextUInt64();
        Rng copy = original;
        ulong[] fromOriginal = Take(original, 3);
        ulong[] fromCopy = Take(copy, 3);
        Assert.Equal(fromOriginal, fromCopy);
        Assert.Equal(Take(new Rng(5), 4)[1..], fromOriginal);
    }

    public static TheoryData<ulong, uint, long, uint, ulong> DeriveVectors => new()
    {
        { 0UL, 0u, 0L, 0u, 0xf255f7ce0e960df8UL },
        { 42UL, 1u, 1L, 0u, 0x574720da09eb2b1cUL },
        { 42UL, 1u, 2L, 0u, 0x82a4c15251c6e38cUL },
        { 42UL, 2u, 1L, 0u, 0xa96fcd0d9a2b39aeUL },
        { 42UL, 1u, 1L, 7u, 0xbbe525ebd81f693eUL },
        { ulong.MaxValue, uint.MaxValue, -1L, uint.MaxValue, 0xd95988c9fc415616UL },
    };

    [Theory]
    [MemberData(nameof(DeriveVectors))]
    public void Derive_MatchesIndependentReference(ulong seed, uint system, long tick, uint partition, ulong firstValue)
    {
        Rng rng = Rng.Derive(seed, system, tick, partition);
        Assert.Equal(firstValue, rng.NextUInt64());
    }

    [Fact]
    public void Derive_IsPureFunctionOfItsInputs()
    {
        Assert.Equal(
            Take(Rng.Derive(7, 3, 100, 2), 16),
            Take(Rng.Derive(7, 3, 100, 2), 16));
    }

    [Fact]
    public void Derive_DifferentComponentsGiveDistinctStreams()
    {
        var firsts = new HashSet<ulong>();
        for (uint system = 0; system < 8; system++)
        for (long tick = 0; tick < 8; tick++)
        for (uint partition = 0; partition < 8; partition++)
        {
            Rng rng = Rng.Derive(42, system, tick, partition);
            Assert.True(firsts.Add(rng.NextUInt64()), $"collision at {system}/{tick}/{partition}");
        }
        Assert.Equal(512, firsts.Count);
    }

    [Fact]
    public void Derive_IsNotSymmetricInSystemTickPartition()
    {
        Assert.NotEqual(Rng.Derive(1, 2, 3, 4).NextUInt64(), Rng.Derive(1, 3, 2, 4).NextUInt64());
        Assert.NotEqual(Rng.Derive(1, 2, 3, 4).NextUInt64(), Rng.Derive(1, 2, 4, 3).NextUInt64());
    }

    [Fact]
    public void Derive_AcceptsExtremeInputs()
    {
        _ = Rng.Derive(ulong.MaxValue, uint.MaxValue, long.MinValue, uint.MaxValue).NextUInt64();
        _ = Rng.Derive(0, 0, long.MaxValue, 0).NextUInt64();
    }

    [Fact]
    public void NextInt_MatchesReferenceVectors()
    {
        var a = new Rng(42);
        int[] expectedA = { 3, 1, 8, 4, 0, 2, 5, 8 };
        foreach (int e in expectedA) Assert.Equal(e, a.NextInt(10));

        var b = new Rng(42);
        int[] expectedB = { 999073361, 478109794, 487777874, 813869659 };
        foreach (int e in expectedB) Assert.Equal(e, b.NextInt(1_000_000_007));

        var c = new Rng(7);
        int[] expectedC = { 550097313, 2094325707, 132229895, 297009326 };
        foreach (int e in expectedC) Assert.Equal(e, c.NextInt(int.MaxValue));
    }

    [Fact]
    public void NextInt_BoundOne_AlwaysZero()
    {
        var rng = new Rng(3);
        for (int i = 0; i < 100; i++) Assert.Equal(0, rng.NextInt(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void NextInt_NonPositiveBound_Throws(int bound)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var rng = new Rng(1);
            return rng.NextInt(bound);
        });
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(100)]
    [InlineData(int.MaxValue)]
    public void NextInt_StaysWithinBound(int bound)
    {
        var rng = new Rng(11);
        for (int i = 0; i < 5000; i++)
        {
            int v = rng.NextInt(bound);
            Assert.InRange(v, 0, bound - 1);
        }
    }

    [Fact]
    public void NextInt_IsRoughlyUniform()
    {
        var rng = new Rng(2024);
        var counts = new int[6];
        const int n = 60_000;
        for (int i = 0; i < n; i++) counts[rng.NextInt(6)]++;
        foreach (int c in counts) Assert.InRange(c, 9_500, 10_500);
    }

    [Fact]
    public void NextFixed01_MatchesReferenceAndStaysInUnitInterval()
    {
        var rng = new Rng(42);
        long[] expected = { 3184996902, 686809907, 1196582743, 1478287871 };
        foreach (long e in expected) Assert.Equal(e, rng.NextFixed01().Raw);

        var many = new Rng(8);
        for (int i = 0; i < 10_000; i++)
        {
            Fixed f = many.NextFixed01();
            Assert.InRange(f.Raw, 0L, Fixed.OneRaw - 1);
        }
    }

    [Fact]
    public void Chance_MatchesReferenceVector()
    {
        var rng = new Rng(42);
        bool[] expected = { false, false, true, true, false, true, false, false, false, false, false, false, false, false, false, false };
        foreach (bool e in expected) Assert.Equal(e, rng.Chance(1, 3));
    }

    [Fact]
    public void Chance_Certainties_DoNotConsumeRandomness()
    {
        var rng = new Rng(5);
        Assert.False(rng.Chance(0, 10));
        Assert.False(rng.Chance(-4, 10));
        Assert.True(rng.Chance(10, 10));
        Assert.True(rng.Chance(11, 10));
        Assert.Equal(new Rng(5).NextUInt64(), rng.NextUInt64());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Chance_NonPositiveDenominator_Throws(int denominator)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var rng = new Rng(1);
            return rng.Chance(1, denominator);
        });
    }

    [Fact]
    public void Chance_FrequencyMatchesProbability()
    {
        var rng = new Rng(77);
        int hits = 0;
        const int n = 40_000;
        for (int i = 0; i < n; i++) if (rng.Chance(1, 4)) hits++;
        Assert.InRange(hits, 9_500, 10_500);
    }

    private const ulong Gamma = 0x9E3779B97F4A7C15UL;

    private static ulong InvertXorShiftRight(ulong y, int shift)
    {
        ulong x = y;
        for (int i = 0; i < 64 / shift + 1; i++) x = y ^ (x >> shift);
        return x;
    }

    private static ulong InverseOddMultiplier(ulong c)
    {
        ulong inv = c;
        for (int i = 0; i < 6; i++) inv *= 2 - c * inv;
        return inv;
    }

    private static ulong InverseMix(ulong y)
    {
        y = InvertXorShiftRight(y, 31);
        y *= InverseOddMultiplier(0x94D049BB133111EBUL);
        y = InvertXorShiftRight(y, 27);
        y *= InverseOddMultiplier(0xBF58476D1CE4E5B9UL);
        return InvertXorShiftRight(y, 30);
    }

    /// <summary>Seed for which the first NextUInt64 returns <paramref name="firstOutput"/> (SplitMix64 output = Mix(seed + gamma)).</summary>
    private static ulong SeedProducingFirstOutput(ulong firstOutput) => InverseMix(firstOutput) - Gamma;

    [Fact]
    public void InverseMix_RoundTripsThroughPublicApi()
    {
        foreach (ulong target in new[] { 0UL, 1UL, ulong.MaxValue, 0x0123456789ABCDEFUL, 0xFFFFFFFF00000000UL })
        {
            var rng = new Rng(SeedProducingFirstOutput(target));
            Assert.Equal(target, rng.NextUInt64());
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(int.MaxValue)]
    public void NextInt_RejectsDrawsAboveTheUnbiasedLimit_AndRedraws(int bound)
    {
        ulong max = ulong.MaxValue;
        ulong limit = max - max % (ulong)bound - 1;
        foreach (ulong rejected in new[] { limit + 1, max })
        {
            ulong seed = SeedProducingFirstOutput(rejected);
            var reference = new Rng(seed);
            reference.NextUInt64();
            ulong second = reference.NextUInt64();
            Assert.True(second <= limit, "test precondition: the redraw must be acceptable");

            var rng = new Rng(seed);
            int result = rng.NextInt(bound);

            Assert.Equal((int)(second % (ulong)bound), result);
            Assert.Equal(reference.NextUInt64(), rng.NextUInt64());
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(7)]
    [InlineData(int.MaxValue)]
    public void NextInt_AcceptsTheLimitItself_WithoutRedraw(int bound)
    {
        ulong max = ulong.MaxValue;
        ulong limit = max - max % (ulong)bound - 1;
        ulong seed = SeedProducingFirstOutput(limit);
        var rng = new Rng(seed);
        Assert.Equal((int)(limit % (ulong)bound), rng.NextInt(bound));
        var afterOneDraw = new Rng(seed);
        afterOneDraw.NextUInt64();
        Assert.Equal(afterOneDraw.NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void Chance_RedrawsOnRejection_LikeNextInt()
    {
        ulong max = ulong.MaxValue;
        ulong seed = SeedProducingFirstOutput(max);
        var expected = new Rng(seed);
        bool viaNextInt = expected.NextInt(10) < 4;
        var actual = new Rng(seed);
        Assert.Equal(viaNextInt, actual.Chance(4, 10));
        Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
    }
}
