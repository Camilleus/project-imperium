using System;
using System.Globalization;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>Chronicle text built only from an event's recorded facts. No generated prose: every number comes from the event's data.</summary>
public static class HistoryFormat
{
    public static string Date(HistoryEventView e) => string.Create(CultureInfo.InvariantCulture, $"Y{e.Year} M{e.Month:D2} D{e.Day:D2}");

    public static string Date(long tick) => string.Create(CultureInfo.InvariantCulture, $"Year {HistoryTimeline.YearOfTick(tick)}, month {tick % HistoryTimeline.TicksPerYear / HistoryTimeline.TicksPerMonth + 1}, day {tick % HistoryTimeline.TicksPerMonth + 1}");

    /// <summary>Compact axis label: year and month, for example <c>Y3 M07</c>.</summary>
    public static string ShortDate(long tick) => string.Create(CultureInfo.InvariantCulture, $"Y{HistoryTimeline.YearOfTick(tick)} M{tick % HistoryTimeline.TicksPerYear / HistoryTimeline.TicksPerMonth + 1:D2}");

    public static string Line(HistoryEventView e, Func<CountryId, string> country)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(country);
        string who = country(e.Primary);
        return e.Kind switch
        {
            HistoryEventKind.CountryFounded => $"{who} was founded.",
            HistoryEventKind.TaxRateChanged => $"{who} changed its tax rate from {ViewFormat.Percent((int)Field(e, "old"))} to {ViewFormat.Percent((int)Field(e, "new"))}.",
            HistoryEventKind.PublicSpendingChanged => $"{who} changed its monthly public spending from {Permille(Field(e, "old"))} to {Permille(Field(e, "new"))} of the treasury.",
            HistoryEventKind.GovernmentPurchasesChanged => $"{who} changed its government purchases: budget {Permille(Field(e, "oldBudget"))} to {Permille(Field(e, "newBudget"))} of the treasury.",
            HistoryEventKind.ProvinceOccupied => $"{who} occupied {Provinces(e)}.",
            HistoryEventKind.ProvinceLiberated => $"{who} liberated {Provinces(e)}.",
            HistoryEventKind.ProvinceTransferred => $"{Provinces(e)} passed to {who}.",
            HistoryEventKind.ProvinceIntegrated => $"{who} integrated {Provinces(e)}.",
            _ => $"Event {e.Id} ({e.Kind}).",
        };
    }

    /// <summary>One compact line for list rows; <see cref="Line"/> has the full sentence.</summary>
    public static string Short(HistoryEventView e, Func<CountryId, string> country)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(country);
        string who = country(e.Primary);
        return e.Kind switch
        {
            HistoryEventKind.CountryFounded => $"{who} founded",
            HistoryEventKind.TaxRateChanged => $"{who}: tax {ViewFormat.Percent((int)Field(e, "old"))} → {ViewFormat.Percent((int)Field(e, "new"))}",
            HistoryEventKind.PublicSpendingChanged => $"{who}: spending {Permille(Field(e, "old"))} → {Permille(Field(e, "new"))}",
            HistoryEventKind.GovernmentPurchasesChanged => $"{who}: purchases {Permille(Field(e, "oldBudget"))} → {Permille(Field(e, "newBudget"))}",
            _ => Line(e, country),
        };
    }

    public static string Kind(HistoryEventKind kind) => kind switch
    {
        HistoryEventKind.CountryFounded => "Founding",
        HistoryEventKind.TaxRateChanged => "Tax",
        HistoryEventKind.PublicSpendingChanged => "Spending",
        HistoryEventKind.GovernmentPurchasesChanged => "Purchases",
        HistoryEventKind.ProvinceOccupied => "Occupation",
        HistoryEventKind.ProvinceLiberated => "Liberation",
        HistoryEventKind.ProvinceTransferred => "Transfer",
        HistoryEventKind.ProvinceIntegrated => "Integration",
        _ => kind.ToString(),
    };

    private static long Field(HistoryEventView e, string key)
    {
        foreach (HistoryFieldView f in e.Data)
        {
            if (f.Key == key) return f.Value;
        }
        throw new ArgumentException($"Event {e.Id} has no field '{key}'", nameof(e));
    }

    private static string Permille(long value) => (value / 10.0).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string Provinces(HistoryEventView e) => e.Provinces.IsEmpty
        ? "a province"
        : string.Join(", ", System.Linq.Enumerable.Select(e.Provinces, p => "province " + p.Value.ToString(CultureInfo.InvariantCulture)));
}
