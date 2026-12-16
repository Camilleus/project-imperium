using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Sim.Tests;

public class C4MarketTests
{
    private static Simulation Create(ulong seed, Ruleset? ruleset = null) =>
        Simulation.Create(new WorldParams(seed, 3, ImmutableArray.Create(1), ruleset));

    [Fact]
    public void MarketTradesAndHouseholdConsumptionUseExplicitLedgerPostings()
    {
        Simulation sim = Create(42);
        Quantity[] before = sim.Economy.StockTotals.ToArray();
        sim.RunTick(Array.Empty<SimInput>());
        EconomySnapshot after = sim.Economy;
        Assert.Contains(after.Markets.SelectMany(market => market.Goods), good => good.Volume > Quantity.Zero);
        Assert.True(sim.EconomyFlows.Consumed.Any(quantity => quantity > Quantity.Zero));
        for (int good = 0; good < before.Length; good++)
        {
            Assert.Equal(before[good] + sim.EconomyFlows.Produced[good] - sim.EconomyFlows.Consumed[good], after.StockTotals[good]);
        }
        Assert.Empty(sim.Audit.Violations);
    }

    [Fact]
    public void PurchasesTransferMoneyWithoutChangingTotalMoney()
    {
        Simulation sim = Create(42);
        Money before = sim.Audit.TotalMoney;
        Money mintedBefore = sim.Audit.Minted;
        sim.RunTick(Array.Empty<SimInput>());
        Assert.Equal(before + (sim.Audit.Minted - mintedBefore), sim.Audit.TotalMoney);
        Assert.Contains(sim.Economy.Markets.SelectMany(market => market.Goods), good => good.Volume > Quantity.Zero);
        Assert.Empty(sim.Audit.Violations);
    }

    [Fact]
    public void PricesRespondToDemandAndRemainWithinConfiguredBounds()
    {
        Simulation sim = Create(42);
        EconomicRules rules = HistoricalRuleset.Economy;
        EconomySnapshot previous = sim.Economy;
        for (int tick = 0; tick < 20; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            EconomySnapshot current = sim.Economy;
            foreach (MarketSnapshot market in current.Markets)
            {
                foreach (MarketGoodSnapshot good in market.Goods)
                {
                    Money basePrice = rules.Goods[good.GoodId - 1].BasePrice;
                    Assert.InRange(good.Price.Milli, basePrice.MulRatio(rules.PriceFloorPermille, 1000).Milli, basePrice.MulRatio(rules.PriceCeilingPermille, 1000).Milli);
                    MarketGoodSnapshot old = previous.Markets[market.CountryId - 1].Goods[good.GoodId - 1];
                    Assert.InRange(good.Price.Milli, old.Price.MulRatio(1000 - rules.PriceChangeLimitPermille, 1000).Milli, old.Price.MulRatio(1000 + rules.PriceChangeLimitPermille, 1000).Milli);
                }
            }
            previous = current;
        }
        Assert.Contains(sim.Economy.Markets.SelectMany(market => market.Goods), good => good.Demand > good.Supply && good.Price > rules.Goods[good.GoodId - 1].BasePrice);
    }

    [Fact]
    public void MarketClearingIsDeterministicAcrossRepeatedRuns()
    {
        Simulation first = Create(42);
        Simulation second = Create(42);
        for (int tick = 0; tick < 30; tick++)
        {
            first.RunTick(Array.Empty<SimInput>());
            second.RunTick(Array.Empty<SimInput>());
        }
        Assert.Equal(first.StateHash(), second.StateHash());
        Assert.Equal(
            first.Economy.Markets.SelectMany(market => market.Goods).ToArray(),
            second.Economy.Markets.SelectMany(market => market.Goods).ToArray());
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(777UL)]
    public void MultipleSeedsProduceAuditableMarketResults(ulong seed)
    {
        Simulation first = Create(seed);
        Simulation second = Create(seed);
        for (int tick = 0; tick < 10; tick++)
        {
            first.RunTick(Array.Empty<SimInput>());
            second.RunTick(Array.Empty<SimInput>());
            Assert.Empty(first.Audit.Violations);
            Assert.Empty(second.Audit.Violations);
        }
        Assert.Equal(first.StateHash(), second.StateHash());
    }

    [Fact]
    public void EmptySupplyDoesNotCreateGoodsOrMoney()
    {
        EconomicRules rules = HistoricalRuleset.Economy with
        {
            Recipes = HistoricalRuleset.Economy.Recipes.SetItem(0, HistoricalRuleset.Economy.Recipes[0] with
            {
                OutputGood = Goods.Fish,
                Inputs = ImmutableArray.Create(new RecipeInput(Goods.Fish, Quantity.FromUnits(1))),
            }),
        };
        Simulation sim = Create(42, Ruleset.HistoricalM1 with { Economy = rules });
        Money before = sim.Audit.TotalMoney;
        Money mintedBefore = sim.Audit.Minted;
        sim.RunTick(Array.Empty<SimInput>());
        Assert.Equal(before + (sim.Audit.Minted - mintedBefore), sim.Audit.TotalMoney);
        Assert.Empty(sim.Audit.Violations);
    }
}
