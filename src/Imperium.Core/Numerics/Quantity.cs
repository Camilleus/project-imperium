using System;
using System.Globalization;

namespace Imperium.Core.Numerics;

/// <summary>Amount of a good in thousandths of its natural unit.</summary>
public readonly record struct Quantity(long Milli) : IComparable<Quantity>
{
    public const long Scale = 1000;

    public static readonly Quantity Zero = new(0);

    public static Quantity FromUnits(long units) => new(checked(units * Scale));

    public Quantity MulRatio(long numerator, long denominator)
    {
        if (denominator == 0) throw new DivideByZeroException();
        return new Quantity(checked((long)((Int128)Milli * numerator / denominator)));
    }

    public Quantity Times(Fixed factor) => new(checked((long)((Int128)Milli * factor.Raw / Fixed.OneRaw)));

    public static void Split(Quantity total, ReadOnlySpan<long> weights, Span<Quantity> parts)
    {
        if (parts.Length != weights.Length) throw new ArgumentException("parts and weights must have equal length");
        Span<long> raw = weights.Length <= 64 ? stackalloc long[weights.Length] : new long[weights.Length];
        Apportion.Split(total.Milli, weights, raw);
        for (int i = 0; i < raw.Length; i++) parts[i] = new Quantity(raw[i]);
    }

    public int CompareTo(Quantity other) => Milli.CompareTo(other.Milli);

    public static Quantity operator +(Quantity a, Quantity b) => new(checked(a.Milli + b.Milli));

    public static Quantity operator -(Quantity a, Quantity b) => new(checked(a.Milli - b.Milli));

    public static Quantity operator -(Quantity a) => new(checked(-a.Milli));

    public static bool operator <(Quantity a, Quantity b) => a.Milli < b.Milli;

    public static bool operator >(Quantity a, Quantity b) => a.Milli > b.Milli;

    public static bool operator <=(Quantity a, Quantity b) => a.Milli <= b.Milli;

    public static bool operator >=(Quantity a, Quantity b) => a.Milli >= b.Milli;

    public override string ToString()
    {
        ulong abs = Milli < 0 ? (ulong)(-(Int128)Milli) : (ulong)Milli;
        string sign = Milli < 0 ? "-" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{abs / Scale}.{abs % Scale:D3}");
    }
}
