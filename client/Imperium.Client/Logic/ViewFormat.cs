using System.Globalization;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>Text formatting for panels. Pure functions over snapshot values.</summary>
public static class ViewFormat
{
    public static string Date(WorldSnapshot s) =>
        string.Create(CultureInfo.InvariantCulture, $"Year {s.Year}, month {s.Month}, day {s.Day}");

    /// <summary>Whole units with thousands separators; <paramref name="milli"/> is raw milli-units.</summary>
    public static string Money(long milli) => (milli / 1000).ToString("N0", CultureInfo.InvariantCulture);

    public static string Percent(int basisPoints) => (basisPoints / 100.0).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    public static string Population(int people) => people.ToString("N0", CultureInfo.InvariantCulture);

    public static string Title(string key) => key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..];

    public static string Richness(int richness) => new string('●', richness) + new string('○', 5 - richness);

    public static string Describe(Reject reason) => reason switch
    {
        Reject.None => "accepted",
        Reject.NotController => "you do not control that country",
        Reject.OutOfRange => "value out of the allowed range",
        Reject.UnknownTarget => "no such country",
        _ => "command not supported",
    };
}
