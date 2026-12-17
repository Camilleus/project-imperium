using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client.Tests;

public class PurchaseFormatTests
{
    private static readonly ControllerId Player = new(1);
    private static MarketGoodView Good(long ordered, long funded, long bought) => new(new GoodId(7), 2000, 1_000_000, 100_000, 100_000, 50_000, ordered, funded, bought, 0);

    [Fact]
    public void OutcomeSaysFilledWhenEverythingOrderedWasBought() => Assert.Equal("filled", EconomyFormat.PurchaseOutcome(Good(5000, 5000, 5000)));

    [Fact]
    public void OutcomeSaysNothingToBuyWhenNothingWasOrdered() => Assert.Contains("nothing to buy", EconomyFormat.PurchaseOutcome(Good(0, 0, 0)));

    [Theory]
    [InlineData(10_000, 4_000, 4_000, "partly filled, limited by the budget")]
    [InlineData(10_000, 10_000, 6_000, "partly filled, limited by the supply")]
    [InlineData(10_000, 4_000, 2_000, "partly filled, limited by the budget and the supply")]
    [InlineData(10_000, 0, 0, "rejected, limited by the budget")]
    [InlineData(10_000, 10_000, 0, "rejected, limited by the supply")]
    public void OutcomeNamesWhatStoppedTheOrder(long ordered, long funded, long bought, string expected) => Assert.Equal(expected, EconomyFormat.PurchaseOutcome(Good(ordered, funded, bought)));

    [Fact]
    public void ReportShowsOnlyChosenGoodsAndTheirOutcome()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player)));
        int bread = 1 << (7 - 1);
        host.Submit(new SetGovernmentPurchases(Player, new CountryId(1), 800, bread));
        host.Advance(120);
        WorldSnapshot world = host.SnapshotFor(Player);
        CountryEconomyView view = world.Economy!.Countries.Single();
        string text = EconomyFormat.Purchases(view, world.Countries[0], world.Goods);
        Assert.Contains("Bread: ordered", text);
        Assert.DoesNotContain("Grain: ordered", text);
        Assert.Contains("80.0% of the treasury per month", text);
        Assert.Contains("Spent last day", text);
    }

    [Fact]
    public void ReportSaysOffWhenNoPolicyIsSet()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player)));
        host.Advance(10);
        WorldSnapshot world = host.SnapshotFor(Player);
        Assert.Contains("Off.", EconomyFormat.Purchases(world.Economy!.Countries.Single(), world.Countries[0], world.Goods));
    }

    [Fact]
    public void ViewOffersOnlyGoodsHouseholdsNeedAndBudgetCountsInTheTreasuryLine()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player)));
        host.Submit(new SetGovernmentPurchases(Player, new CountryId(1), 500, 1 << 6));
        host.Advance(60);
        WorldSnapshot world = host.SnapshotFor(Player);
        CountryEconomyView view = world.Economy!.Countries.Single();
        Assert.True(EconomyFormat.InMask(view.ProcurableGoodsMask, new GoodId(7)));
        Assert.False(EconomyFormat.InMask(view.ProcurableGoodsMask, new GoodId(9)));
        Assert.Contains("goods bought for households", EconomyFormat.Budget(view));
    }

    [Fact]
    public void HistoryKeepsMonthlyPurchaseSpending()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(Player)));
        host.Submit(new SetGovernmentPurchases(Player, new CountryId(1), 600, 1 << 6));
        var history = new EconomyHistory();
        for (int month = 0; month < 4; month++)
        {
            host.Advance(30);
            history.Observe(host.SnapshotFor(Player));
        }
        Assert.Equal(4, history.Samples.Count);
        Assert.Contains(history.Samples, s => s.PurchasesMilli > 0);
    }
}
