using Imperium.Core.Numerics;
using Imperium.Core.Random;

namespace Imperium.Core.Hashing;

/// <summary>Order-sensitive 64-bit state hash used to compare simulation runs across threads, processes and operating systems.</summary>
public struct StateHasher
{
    private ulong _hash;

    public StateHasher() => _hash = 0xCBF29CE484222325UL;

    public readonly ulong Value => _hash;

    public void Add(ulong value) => _hash = Rng.Mix(_hash ^ value) + 0x9E3779B97F4A7C15UL;

    public void Add(long value) => Add((ulong)value);

    public void Add(int value) => Add((ulong)(uint)value);

    public void Add(Fixed value) => Add(value.Raw);

    public void Add(Money value) => Add(value.Milli);

    public void Add(Quantity value) => Add(value.Milli);
}
