using System;
using System.Globalization;

namespace Imperium.Core.Time;

/// <summary>Calendar date on the internal 12 x 30 day calendar. Day 0 is year 0, month 1, day 1.</summary>
public readonly record struct GameDate(long TotalDays) : IComparable<GameDate>
{
    public const int DaysPerMonth = 30;
    public const int MonthsPerYear = 12;
    public const int DaysPerYear = DaysPerMonth * MonthsPerYear;

    public static GameDate From(long year, int month, int day)
    {
        if (month is < 1 or > MonthsPerYear) throw new ArgumentOutOfRangeException(nameof(month));
        if (day is < 1 or > DaysPerMonth) throw new ArgumentOutOfRangeException(nameof(day));
        return new GameDate(checked(year * DaysPerYear + (month - 1) * DaysPerMonth + (day - 1)));
    }

    public long Year => FloorDiv(TotalDays, DaysPerYear);

    public int Month => (int)(FloorMod(TotalDays, DaysPerYear) / DaysPerMonth) + 1;

    public int Day => (int)(FloorMod(TotalDays, DaysPerMonth)) + 1;

    public GameDate AddDays(long days) => new(checked(TotalDays + days));

    public int CompareTo(GameDate other) => TotalDays.CompareTo(other.TotalDays);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Year}-{Month:D2}-{Day:D2}");

    private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    private static long FloorMod(long a, long b) => a - FloorDiv(a, b) * b;
}
