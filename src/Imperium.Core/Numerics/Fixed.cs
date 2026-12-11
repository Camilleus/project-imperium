using System;
using System.Globalization;

namespace Imperium.Core.Numerics;

/// <summary>Signed Q32.32 fixed-point number. Arithmetic is checked and truncates toward zero.</summary>
public readonly record struct Fixed(long Raw) : IComparable<Fixed>
{
    public const int FractionBits = 32;
    public const long OneRaw = 1L << FractionBits;

    public static readonly Fixed Zero = new(0);
    public static readonly Fixed One = new(OneRaw);
    public static readonly Fixed MaxValue = new(long.MaxValue);
    public static readonly Fixed MinValue = new(long.MinValue);

    public static Fixed FromInt(int value) => new((long)value << FractionBits);

    public static Fixed FromRatio(long numerator, long denominator)
    {
        if (denominator == 0) throw new DivideByZeroException();
        Int128 scaled = (Int128)numerator << FractionBits;
        return new Fixed(checked((long)(scaled / denominator)));
    }

    public int ToIntTruncated() => checked((int)(Raw / OneRaw));

    public int ToIntFloor() => checked((int)(Raw >> FractionBits));

    public Fixed Abs() => Raw < 0 ? new Fixed(checked(-Raw)) : this;

    public static Fixed Min(Fixed a, Fixed b) => a.Raw <= b.Raw ? a : b;

    public static Fixed Max(Fixed a, Fixed b) => a.Raw >= b.Raw ? a : b;

    public static Fixed Clamp(Fixed value, Fixed min, Fixed max)
    {
        if (min.Raw > max.Raw) throw new ArgumentException("min must not exceed max");
        return value.Raw < min.Raw ? min : value.Raw > max.Raw ? max : value;
    }

    /// <summary>Largest value whose square does not exceed the argument (floor of the real square root).</summary>
    public Fixed Sqrt()
    {
        if (Raw < 0) throw new ArgumentOutOfRangeException(nameof(Raw), "square root of a negative value");
        UInt128 target = (UInt128)(ulong)Raw << FractionBits;
        UInt128 lo = 0;
        UInt128 hi = (UInt128)1 << 64;
        while (lo < hi)
        {
            UInt128 mid = (lo + hi + 1) >> 1;
            if (mid * mid <= target) lo = mid; else hi = mid - 1;
        }
        return new Fixed((long)(ulong)lo);
    }

    public int CompareTo(Fixed other) => Raw.CompareTo(other.Raw);

    public static Fixed operator +(Fixed a, Fixed b) => new(checked(a.Raw + b.Raw));

    public static Fixed operator -(Fixed a, Fixed b) => new(checked(a.Raw - b.Raw));

    public static Fixed operator -(Fixed a) => new(checked(-a.Raw));

    public static Fixed operator *(Fixed a, Fixed b)
    {
        Int128 product = (Int128)a.Raw * b.Raw;
        return new Fixed(checked((long)(product / OneRaw)));
    }

    public static Fixed operator /(Fixed a, Fixed b)
    {
        if (b.Raw == 0) throw new DivideByZeroException();
        Int128 scaled = (Int128)a.Raw << FractionBits;
        return new Fixed(checked((long)(scaled / b.Raw)));
    }

    public static bool operator <(Fixed a, Fixed b) => a.Raw < b.Raw;

    public static bool operator >(Fixed a, Fixed b) => a.Raw > b.Raw;

    public static bool operator <=(Fixed a, Fixed b) => a.Raw <= b.Raw;

    public static bool operator >=(Fixed a, Fixed b) => a.Raw >= b.Raw;

    /// <summary>Invariant decimal text with six fractional digits (truncated), computed with integer math only.</summary>
    public override string ToString()
    {
        bool negative = Raw < 0;
        UInt128 magnitude = negative ? (UInt128)(-(Int128)Raw) : (UInt128)Raw;
        ulong whole = (ulong)(magnitude >> FractionBits);
        ulong frac = (ulong)(magnitude & (OneRaw - 1));
        ulong micro = (ulong)(((UInt128)frac * 1_000_000) >> FractionBits);
        string sign = negative ? "-" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{whole}.{micro:D6}");
    }
}
