using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>Text for the economy panel. Pure functions over <see cref="CountryEconomyView"/>; no simulation state is read.</summary>
public static class EconomyFormat
{
    public static string Permille(int permille) => (permille / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    public static string EmploymentRate(CountryEconomyView view) =>
        view.Workforce <= 0 ? "n/a" : Permille((int)(view.Employed * 1000 / view.Workforce));

    /// <summary>Price in whole currency units with two decimals; <paramref name="milli"/> is raw milli-units.</summary>
    public static string Price(long milli) => (milli / 1000.0).ToString("0.00", CultureInfo.InvariantCulture);

    public static string Amount(long milli) => (milli / 1000).ToString("N0", CultureInfo.InvariantCulture);

    public static string CohortName(string key) => key.StartsWith("cohort.", System.StringComparison.Ordinal) ? ViewFormat.Title(key[7..]) : key;

    /// <summary>"shortage" when buyers want more than is for sale, "surplus" when stock covers over ten times the demand, otherwise empty.</summary>
    public static string MarketStatus(MarketGoodView good)
    {
        if (good.DemandMilli > good.SupplyMilli) return "shortage";
        if (good.DemandMilli > 0 && good.SupplyMilli >= good.DemandMilli * 10) return "surplus";
        if (good.DemandMilli == 0 && good.SupplyMilli > 0) return "surplus";
        return string.Empty;
    }

    public static string Report(CountryEconomyView view, ImmutableArray<GoodView> goods)
    {
        var sb = new StringBuilder();
        sb.Append("[color=#f7cc52]People[/color]\n");
        sb.Append($"  Population {ViewFormat.Population((int)view.Population)}   workforce {ViewFormat.Population((int)view.Workforce)}\n");
        sb.Append($"  Employed {ViewFormat.Population((int)view.Employed)} ({EmploymentRate(view)} of workforce)\n");
        sb.Append($"  Needs met {Permille(view.NeedSatisfactionPermille)}\n");
        foreach (CohortView cohort in view.Cohorts)
        {
            sb.Append($"  {CohortName(cohort.Kind)}: {ViewFormat.Population((int)cohort.Population)} people, needs met {Permille(cohort.NeedSatisfactionPermille)}, cash {Amount(cohort.CashMilli)}\n");
        }

        sb.Append("\n[color=#f7cc52]Money[/color]\n");
        sb.Append($"  Treasury {Amount(view.TreasuryMilli)}   households {Amount(view.HouseholdCashMilli)}   firms {Amount(view.CompanyCashMilli)}\n");
        CountryFlowView flow = view.LastTick;
        sb.Append($"  Last day: wages {Amount(flow.WagesMilli)}, tax {Amount(flow.TaxMilli)}, public spending {Amount(flow.PublicSpendingMilli)}, dividends {Amount(flow.DividendsMilli)}\n");

        sb.Append("\n[color=#f7cc52]Markets[/color]  [color=#b9ad94]price · bought/day · stock[/color]\n");
        foreach (MarketGoodView good in view.Goods)
        {
            string name = goods[good.Good.Value - 1].Name;
            string status = MarketStatus(good);
            string tag = status.Length == 0 ? string.Empty : status == "shortage" ? "  [color=#d9694f]shortage[/color]" : "  [color=#b9ad94]surplus[/color]";
            sb.Append($"  {name}: {Price(good.PriceMilli)} · {Amount(good.VolumeMilli)} · {Amount(good.StockMilli)}{tag}\n");
        }
        return sb.ToString();
    }
}
