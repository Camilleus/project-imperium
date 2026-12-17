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

    /// <summary>Signed whole-unit amount with an explicit plus for gains.</summary>
    public static string Signed(long milli) => (milli >= 0 ? "+" : "-") + Amount(System.Math.Abs(milli));

    /// <summary>Change of a per-mille rate over a period, in percentage points ("+1.5 pp"); "n/a" when no earlier reading exists.</summary>
    public static string PointChange(int nowPermille, int? beforePermille) =>
        beforePermille is not { } before ? "n/a" : ((nowPermille - before) / 10.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " pp";

    /// <summary>The treasury's income and outgoings for the last day and what that means for its balance.</summary>
    public static string Budget(CountryEconomyView view)
    {
        CountryFlowView f = view.LastTick;
        long income = f.TaxMilli + f.TreasuryDividendsMilli;
        long outgoings = f.PublicSpendingMilli + f.TreasuryInjectionMilli + f.GovernmentPurchasesMilli;
        long net = income - outgoings;
        var sb = new StringBuilder();
        sb.Append("[color=#f7cc52]Budget[/color]  [color=#b9ad94]per day, last day[/color]\n");
        sb.Append($"  In:  wage tax {Amount(f.TaxMilli)}, dividends from state firms {Amount(f.TreasuryDividendsMilli)}\n");
        sb.Append($"  Out: payout to households {Amount(f.PublicSpendingMilli)}, goods bought for households {Amount(f.GovernmentPurchasesMilli)}, wages funded for state firms {Amount(f.TreasuryInjectionMilli)}\n");
        sb.Append($"  Net {Signed(net)} a day");
        if (net < 0 && view.TreasuryMilli > 0) sb.Append($"; at this rate the treasury lasts {(view.TreasuryMilli / -net).ToString("N0", CultureInfo.InvariantCulture)} days");
        sb.Append('\n');
        return sb.ToString();
    }

    /// <summary>Movement of the key indicators since 1 and 6 months ago.</summary>
    public static string Trends(EconomyHistory history)
    {
        var sb = new StringBuilder();
        sb.Append("[color=#f7cc52]Trends[/color]  [color=#b9ad94]since 1 month · 6 months[/color]\n");
        if (history.Samples.Count < 2)
        {
            sb.Append("  Advance time to build a history.\n");
            return sb.ToString();
        }
        EconomySample now = history.Samples[^1];
        EconomySample? m1 = history.Back(1);
        EconomySample? m6 = history.Back(6);
        string Pop(EconomySample? s) => s is not { } v || v.Population == 0 ? "n/a" : ((now.Population - v.Population) * 100.0 / v.Population).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%";
        string Tre(EconomySample? s) => s is not { } v ? "n/a" : Signed(now.TreasuryMilli - v.TreasuryMilli);
        sb.Append($"  Employment {PointChange(now.EmploymentPermille, m1?.EmploymentPermille)} · {PointChange(now.EmploymentPermille, m6?.EmploymentPermille)}\n");
        sb.Append($"  Needs met {PointChange(now.NeedsPermille, m1?.NeedsPermille)} · {PointChange(now.NeedsPermille, m6?.NeedsPermille)}\n");
        sb.Append($"  Population {Pop(m1)} · {Pop(m6)}\n");
        sb.Append($"  Treasury {Tre(m1)} · {Tre(m6)}\n");
        return sb.ToString();
    }

    /// <summary>Whether the purchase policy of <paramref name="mask"/> includes <paramref name="good"/> (bit <c>good id - 1</c>).</summary>
    public static bool InMask(int mask, GoodId good) => (mask >> (good.Value - 1) & 1) != 0;

    /// <summary>
    /// Why the last day's order for one good ended as it did. "filled": everything wanted was bought. "partly" and "rejected" say what stopped it: the budget (the monthly share of the treasury
    /// had been used up for the day) or the market (not enough on sale). "nothing to buy": households covered their own need, so the treasury did not order.
    /// </summary>
    public static string PurchaseOutcome(MarketGoodView good)
    {
        if (good.OrderedMilli <= 0) return "nothing to buy, households cover their own need";
        if (good.BoughtMilli >= good.OrderedMilli) return "filled";
        bool budgetLimited = good.FundedMilli < good.OrderedMilli;
        bool supplyLimited = good.BoughtMilli < good.FundedMilli;
        string cause = budgetLimited && supplyLimited ? "the budget and the supply" : budgetLimited ? "the budget" : "the supply";
        if (good.BoughtMilli <= 0) return "rejected, limited by " + cause;
        return "partly filled, limited by " + cause;
    }

    /// <summary>The player's purchase policy, what the treasury ordered and bought for each chosen good on the last day, and a short history of the daily spending.</summary>
    public static string Purchases(CountryEconomyView view, CountryView country, ImmutableArray<GoodView> goods, EconomyHistory? history = null)
    {
        var sb = new StringBuilder();
        sb.Append("[color=#f7cc52]Government purchases[/color]  [color=#b9ad94]goods bought for households[/color]\n");
        if (country.PurchaseBudgetPermille <= 0 || country.PurchaseGoodsMask == 0)
        {
            sb.Append("  Off. The treasury buys nothing; households spend only the cash they have.\n");
            return sb.ToString();
        }
        long dailyCap = view.TreasuryMilli * country.PurchaseBudgetPermille / 30_000;
        sb.Append($"  Budget {Permille(country.PurchaseBudgetPermille)} of the treasury per month, about {Amount(dailyCap)} a day at today's balance\n");
        sb.Append($"  Spent last day {Amount(view.LastTick.GovernmentPurchasesMilli)}\n");
        foreach (MarketGoodView good in view.Goods)
        {
            if (!InMask(country.PurchaseGoodsMask, good.Good)) continue;
            string name = goods[good.Good.Value - 1].Name;
            sb.Append($"  {name}: ordered {Amount(good.OrderedMilli)}, allowed {Amount(good.FundedMilli)}, bought {Amount(good.BoughtMilli)} at {Price(good.PriceMilli)} — {PurchaseOutcome(good)}\n");
        }
        if (history is { Samples.Count: > 0 })
        {
            sb.Append("  Spent per day, by month: ");
            int from = System.Math.Max(0, history.Samples.Count - 6);
            for (int i = from; i < history.Samples.Count; i++) sb.Append(Amount(history.Samples[i].PurchasesMilli)).Append(i < history.Samples.Count - 1 ? " · " : string.Empty);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public static string Report(CountryEconomyView view, ImmutableArray<GoodView> goods, EconomyHistory? history = null, CountryView? country = null)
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

        if (history is not null) sb.Append('\n').Append(Trends(history));
        sb.Append('\n').Append(Budget(view));
        if (country is { } owner) sb.Append('\n').Append(Purchases(view, owner, goods, history));

        sb.Append("\n[color=#f7cc52]Money[/color]\n");
        sb.Append($"  Treasury {Amount(view.TreasuryMilli)}   households {Amount(view.HouseholdCashMilli)}   firms {Amount(view.CompanyCashMilli)}\n");
        CountryFlowView flow = view.LastTick;
        sb.Append($"  Last day: wages {Amount(flow.WagesMilli)}, dividends to all owners {Amount(flow.DividendsMilli)}\n");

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
