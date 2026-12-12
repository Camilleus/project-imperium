using System;
using Imperium.Core.Numerics;

namespace Imperium.Core.Random;

/// <summary>
/// SplitMix64 stream. A mutable struct: always pass by <c>ref</c>, never copy a stream you intend to keep using.
/// </summary>
public struct Rng
{
    private ulong _state;

    public Rng(ulong seed) => _state = seed;

    /// <summary>Derives an independent stream for a system partition; the result does not depend on execution order or thread count.</summary>
    public static Rng Derive(ulong worldSeed, uint systemId, long tick, uint partition)
    {
        ulong h = Mix(worldSeed ^ 0x9E3779B97F4A7C15UL);
        h = Mix(h ^ systemId);
        h = Mix(h ^ (ulong)tick);
        h = Mix(h ^ partition);
        return new Rng(h);
    }

    public ulong NextUInt64()
    {
        _state += 0x9E3779B97F4A7C15UL;
        return Mix(_state);
    }

    /// <summary>Uniform integer in [0, bound) without modulo bias.</summary>
    public int NextInt(int bound)
    {
        if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
        ulong limit = ulong.MaxValue - (ulong.MaxValue % (ulong)bound) - 1;
        ulong value;
        do
        {
            value = NextUInt64();
        }
        while (value > limit);
        return (int)(value % (ulong)bound);
    }

    /// <summary>Uniform value in [0, 1).</summary>
    public Fixed NextFixed01() => new((long)(NextUInt64() >> 32));

    /// <summary>True with probability <paramref name="numerator"/>/<paramref name="denominator"/>.</summary>
    public bool Chance(int numerator, int denominator)
    {
        if (denominator <= 0) throw new ArgumentOutOfRangeException(nameof(denominator));
        if (numerator <= 0) return false;
        return numerator >= denominator || NextInt(denominator) < numerator;
    }

    internal static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
