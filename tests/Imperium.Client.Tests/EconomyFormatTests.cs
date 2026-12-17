using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client.Tests;

public class EconomyFormatTests
{
    private static readonly ControllerId Player = new(1);

    private static (CountryEconomyView View, WorldSnapshot World) Played(int days)
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player)));
        host.Advance(days);
        WorldSnapshot world = host.SnapshotFor(Player);
        return (world.Economy!.Countries.Single(), world);
    }

    [Fact]
    public void ReportNamesEveryGoodAndEveryCohortOfTheCountry()
    {
        (CountryEconomyView view, WorldSnapshot world) = Played(20);
        string report = EconomyFormat.Report(view, world.Goods);
        foreach (GoodView good in world.Goods) Assert.Contains(good.Name, report);
        Assert.Contains("Laborer", report);
        Assert.Contains("Artisan", report);
        Assert.Contains("Elite", report);
        Assert.Contains("Treasury", report);
    }

    [Theory]
    [InlineData(0, 0, "n/a")]
    [InlineData(600, 300, "50.0%")]
    [InlineData(600, 0, "0.0%")]
    public void EmploymentRateIsEmployedOverWorkforce(long workforce, long employed, string expected)
    {
        (CountryEconomyView view, _) = Played(1);
        Assert.Equal(expected, EconomyFormat.EmploymentRate(view with { Workforce = workforce, Employed = employed }));
    }

    [Theory]
    [InlineData(100, 50, "shortage")]
    [InlineData(50, 500, "surplus")]
    [InlineData(0, 10, "surplus")]
    [InlineData(100, 200, "")]
    public void MarketStatusFlagsShortagesAndSurpluses(long demand, long supply, string expected)
    {
        var good = new MarketGoodView(new GoodId(1), 1000, supply, demand, 0, 0);
        Assert.Equal(expected, EconomyFormat.MarketStatus(good));
    }

    [Fact]
    public void FormatsPermilleAndPrices()
    {
        Assert.Equal("83.4%", EconomyFormat.Permille(834));
        Assert.Equal("1.25", EconomyFormat.Price(1250));
        Assert.Equal("Laborer", EconomyFormat.CohortName("cohort.laborer"));
    }

    [Fact]
    public void BudgetNetsIncomeAgainstOutgoingsAndWarnsWhenTheTreasuryShrinks()
    {
        (CountryEconomyView view, _) = Played(5);
        var flow = new CountryFlowView(0, 3000, 5000, 0, 0, 0, TreasuryDividendsMilli: 1000, TreasuryInjectionMilli: 2000);
        string text = EconomyFormat.Budget(view with { LastTick = flow, TreasuryMilli = 20000 });
        Assert.Contains("Net -3 a day", text);
        Assert.Contains("lasts 6 days", text);
        string surplus = EconomyFormat.Budget(view with { LastTick = flow with { PublicSpendingMilli = 0, TreasuryInjectionMilli = 0 } });
        Assert.Contains("Net +4 a day", surplus);
        Assert.DoesNotContain("lasts", surplus);
    }

    [Fact]
    public void HistoryKeepsOneSamplePerMonthAndRestartsOnALoadedEarlierGame()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player)));
        var history = new EconomyHistory();
        for (int day = 0; day < 95; day++)
        {
            host.Advance(1);
            history.Observe(host.SnapshotFor(Player));
        }
        Assert.Equal(4, history.Samples.Count);
        Assert.Contains("since 1 month", EconomyFormat.Trends(history));
        Assert.Contains("pp ·", EconomyFormat.Trends(history).Split('\n')[1]);
        Assert.Equal(history.Samples[^2], history.Back(1));
        Assert.Null(history.Back(10));

        history.Observe(new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player))).SnapshotFor(Player));
        Assert.Single(history.Samples);
    }

    [Fact]
    public void TrendsAskForMoreTimeWhileHistoryIsShort()
    {
        Assert.Contains("Advance time", EconomyFormat.Trends(new EconomyHistory()));
    }

    [Fact]
    public void SignedAndPointChangeFormatting()
    {
        Assert.Equal("+2", EconomyFormat.Signed(2000));
        Assert.Equal("-2", EconomyFormat.Signed(-2000));
        Assert.Equal("+1.5 pp", EconomyFormat.PointChange(350, 335));
        Assert.Equal("n/a", EconomyFormat.PointChange(350, null));
    }
}
