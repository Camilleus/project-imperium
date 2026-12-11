using System.Collections.Generic;
using System.Numerics;
using Imperium.Core.Random;

namespace Imperium.Core.Tests;

/// <summary>Deterministic input generators (fixed seeds, no System.Random) and BigInteger helpers.</summary>
internal static class TestData
{
    public static readonly long[] EdgeLongs =
    {
        long.MinValue, long.MinValue + 1, -(1L << 62), -(1L << 40), -(1L << 32) - 1, -(1L << 32), -(1L << 32) + 1,
        -1000, -3, -2, -1, 0, 1, 2, 3, 1000,
        (1L << 32) - 1, 1L << 32, (1L << 32) + 1, 1L << 40, 1L << 62, long.MaxValue - 1, long.MaxValue,
    };

    public static List<long> Longs(ulong seed, int randomCount)
    {
        var list = new List<long>(EdgeLongs);
        var rng = new Rng(seed);
        for (int i = 0; i < randomCount; i++)
        {
            ulong bits = rng.NextUInt64();
            int shift = rng.NextInt(64);
            list.Add((long)(bits >> shift) * (rng.NextInt(2) == 0 ? 1 : -1));
        }
        return list;
    }

    public static bool FitsLong(BigInteger value) => value >= long.MinValue && value <= long.MaxValue;

    public static BigInteger ISqrt(BigInteger n)
    {
        if (n.IsZero) return BigInteger.Zero;
        BigInteger x = BigInteger.One << (int)((n.GetBitLength() + 1) / 2);
        while (true)
        {
            BigInteger y = (x + n / x) >> 1;
            if (y >= x) return x;
            x = y;
        }
    }
}
