using System;

namespace Imperium.Core.Numerics;

public static class Apportion
{
    /// <summary>
    /// Splits <paramref name="total"/> in proportion to non-negative <paramref name="weights"/> so that the parts sum exactly to the total.
    /// Remainders go to the largest fractional parts; ties go to the lowest index.
    /// </summary>
    public static void Split(long total, ReadOnlySpan<long> weights, Span<long> parts)
    {
        if (parts.Length != weights.Length) throw new ArgumentException("parts and weights must have equal length");
        if (weights.Length == 0) throw new ArgumentException("at least one weight is required");

        Int128 weightSum = 0;
        foreach (long w in weights)
        {
            if (w < 0) throw new ArgumentOutOfRangeException(nameof(weights), "weights must be non-negative");
            weightSum += w;
        }
        if (weightSum == 0) throw new ArgumentException("weights must not all be zero");

        bool negative = total < 0;
        Int128 magnitude = negative ? -(Int128)total : total;

        Int128 assigned = 0;
        Span<Int128> remainders = weights.Length <= 64 ? stackalloc Int128[weights.Length] : new Int128[weights.Length];
        for (int i = 0; i < weights.Length; i++)
        {
            Int128 scaled = magnitude * weights[i];
            Int128 share = scaled / weightSum;
            remainders[i] = scaled - share * weightSum;
            parts[i] = (long)share;
            assigned += share;
        }

        long leftover = (long)(magnitude - assigned);
        for (; leftover > 0; leftover--)
        {
            int best = -1;
            for (int i = 0; i < weights.Length; i++)
            {
                if (remainders[i] < 0) continue;
                if (best < 0 || remainders[i] > remainders[best]) best = i;
            }
            parts[best]++;
            remainders[best] = -1;
        }

        if (negative)
        {
            for (int i = 0; i < parts.Length; i++) parts[i] = -parts[i];
        }
    }
}
