using System;
using System.Globalization;

namespace Imperium.Core.Numerics;

/// <summary>Amount of a currency in thousandths of its unit of account.</summary>
public readonly record struct Money(long Milli) : IComparable<Money>
{
    public const long Scale = 1000;

    public static readonly Money Zero = new(0);

    public static Money FromUnits(long units) => new(checked(units * Scale));

    public Money MulRatio(long numerator, long denominator)
    {
        if (denominator == 0) throw new DivideByZeroException();
        return new Money(checked((long)((Int128)Milli * numerator / denominator)));
    }

    public Money Times(Fixed factor) => new(checked((long)((Int128)Milli * factor.Raw / Fixed.OneRaw)));

    public static void Split(Money total, ReadOnlySpan<long> weights, Span<Money> parts)
    {
        if (parts.Length != weights.Length) throw new ArgumentException("parts and weights must have equal length");
        Span<long> raw = weights.Length <= 64 ? stackalloc long[weights.Length] : new long[weights.Length];
        Apportion.Split(total.Milli, weights, raw);
        for (int i = 0; i < raw.Length; i++) parts[i] = new Money(raw[i]);
    }

    public int CompareTo(Money other) => Milli.CompareTo(other.Milli);

    public static Money operator +(Money a, Money b) => new(checked(a.Milli + b.Milli));

    public static Money operator -(Money a, Money b) => new(checked(a.Milli - b.Milli));

    public static Money operator -(Money a) => new(checked(-a.Milli));

    public static bool operator <(Money a, Money b) => a.Milli < b.Milli;

    public static bool operator >(Money a, Money b) => a.Milli > b.Milli;

    public static bool operator <=(Money a, Money b) => a.Milli <= b.Milli;

    public static bool operator >=(Money a, Money b) => a.Milli >= b.Milli;

    public override string ToString()
    {
        ulong abs = Milli < 0 ? (ulong)(-(Int128)Milli) : (ulong)Milli;
        string sign = Milli < 0 ? "-" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{abs / Scale}.{abs % Scale:D3}");
    }
}
