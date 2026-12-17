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
}
