using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Sim.Tests;

/// <summary>M1.D: the treasury buys household goods through the ledger, within an explicit budget, and delivers them to households.</summary>
public class GovernmentPurchaseTests
{
    private const int Staples = (1 << (Goods.Grain - 1)) | (1 << (Goods.Fish - 1)) | (1 << (Goods.Bread - 1));

    private static Simulation Create(ulong seed) => Simulation.Create(new WorldParams(seed, 4, ImmutableArray.Create(1, 2, 3, 4)));

    private static Money Treasury(Simulation sim, int country) => sim.Countries().Single(c => c.Id == country).Treasury;

    private static SimInput[] PolicyForAll(int budget, int mask, int tax = 1000, int spending = 1000)
    {
        var inputs = new SimInput[12];
        for (int c = 1; c <= 4; c++)
        {
            inputs[(c - 1) * 3] = new SetTaxRateCommand(c, c, tax);
            inputs[(c - 1) * 3 + 1] = new SetPublicSpendingCommand(c, c, spending);
            inputs[(c - 1) * 3 + 2] = new SetGovernmentPurchasesCommand(c, c, budget, mask);
        }
        return inputs;
    }

    [Fact]
    public void DefaultPolicyBuysNothing()
    {
        Simulation sim = Create(7);
        for (int tick = 0; tick < 240; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            foreach (CountryFlowSnapshot flow in sim.EconomyFlows.Countries) Assert.Equal(Money.Zero, flow.GovernmentPurchases);
        }
        Assert.All(sim.Economy.Markets.SelectMany(m => m.Goods), g => Assert.Equal(Quantity.Zero, g.GovBought));
    }

    [Theory]
    [InlineData(5UL, 100, Staples)]
    [InlineData(5UL, 1000, Staples)]
    [InlineData(19UL, 500, 0b111111111111)]
    public void TreasuryDeltaEqualsReportedFlowsAndLedgerStaysConsistent(ulong seed, int budget, int mask)
    {
        Simulation sim = Create(seed);
        for (int tick = 0; tick < 360; tick++)
        {
            Money[] before = Enumerable.Range(1, 4).Select(c => Treasury(sim, c)).ToArray();
            sim.RunTick(tick == 0 ? PolicyForAll(budget, mask) : Array.Empty<SimInput>());
            for (int c = 1; c <= 4; c++)
            {
                CountryFlowSnapshot flow = sim.EconomyFlows.Countries[c - 1];
                Money expected = flow.Tax + flow.TreasuryDividends - flow.PublicSpending - flow.TreasuryInjected - flow.GovernmentPurchases;
                Assert.Equal(expected, Treasury(sim, c) - before[c - 1]);
                Assert.True(flow.GovernmentPurchases <= (before[c - 1] + flow.Tax).MulRatio(budget, 30_000));
            }
            Assert.Empty(sim.Audit.Violations);
        }
    }

    [Fact]
    public void PurchasesAreCappedByTheDailyBudget()
    {
        Simulation sim = Create(11);
        sim.RunTick(PolicyForAll(300, Staples, tax: 3000, spending: 0));
        for (int tick = 0; tick < 300; tick++)
        {
            Money[] before = Enumerable.Range(1, 4).Select(c => Treasury(sim, c)).ToArray();
            sim.RunTick(Array.Empty<SimInput>());
            for (int c = 1; c <= 4; c++) Assert.True(sim.EconomyFlows.Countries[c - 1].GovernmentPurchases <= (before[c - 1] + sim.EconomyFlows.Countries[c - 1].Tax).MulRatio(300, 30_000));
        }
        Assert.Contains(sim.Economy.Markets.SelectMany(m => m.Goods), g => g.GovBought > Quantity.Zero);
    }

    [Fact]
    public void AnEmptyTreasuryCannotBuyAndNeverGoesNegative()
    {
        Simulation sim = Create(23);
        sim.RunTick(PolicyForAll(1000, Staples, tax: 0, spending: 1000));
        for (int tick = 0; tick < 720; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            for (int c = 1; c <= 4; c++) Assert.True(Treasury(sim, c) >= Money.Zero);
            Assert.Empty(sim.Audit.Violations);
        }
    }

    [Fact]
    public void OnlySelectedGoodsAreBoughtAndTheTreasuryHoldsNoStockAfterDelivery()
    {
        Simulation sim = Create(31);
        int bread = 1 << (Goods.Bread - 1);
        sim.RunTick(PolicyForAll(800, bread));
        for (int tick = 0; tick < 360; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            foreach (MarketSnapshot market in sim.Economy.Markets)
            {
                foreach (MarketGoodSnapshot good in market.Goods)
                {
                    if (good.GoodId != Goods.Bread) Assert.Equal(Quantity.Zero, good.GovBought);
                    Assert.True(good.GovBought <= good.GovFunded && good.GovFunded <= good.GovOrdered);
                    Assert.Equal(Quantity.Zero, good.StateStock);
                }
            }
        }
    }

    [Fact]
    public void PurchasesInOneCountryDoNotTouchAnother()
    {
        Simulation plain = Create(13);
        Simulation bought = Create(13);
        var only = new SimInput[] { new SetGovernmentPurchasesCommand(1, 1, 1000, Staples) };
        plain.RunTick(Array.Empty<SimInput>());
        bought.RunTick(only);
        for (int tick = 1; tick < 360; tick++)
        {
            plain.RunTick(Array.Empty<SimInput>());
            bought.RunTick(Array.Empty<SimInput>());
        }
        Assert.Equal(plain.Countries()[1], bought.Countries()[1]);
        Assert.Equal(plain.Economy.Markets[2], bought.Economy.Markets[2], new MarketComparer());
        Assert.NotEqual(plain.Countries()[0].Treasury, bought.Countries()[0].Treasury);
    }

    [Fact]
    public void ReplayWithTheSameCommandsGivesTheSameHash()
    {
        Simulation a = Create(3);
        Simulation b = Create(3);
        for (int tick = 0; tick < 400; tick++)
        {
            SimInput[] inputs = tick == 0 ? PolicyForAll(400, Staples)
                : tick == 200 ? new SimInput[] { new SetGovernmentPurchasesCommand(2, 2, 100, 1 << (Goods.Wine - 1)) }
                : Array.Empty<SimInput>();
            a.RunTick(inputs);
            b.RunTick(inputs);
            Assert.Equal(a.StateHash(), b.StateHash());
        }
    }

    [Fact]
    public void CommandValidationRejectsUnneededGoodsBadBudgetsAndOutsiders()
    {
        Simulation sim = Create(2);
        Assert.Equal(SimReject.None, sim.Validate(new SetGovernmentPurchasesCommand(1, 1, 250, Staples)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new SetGovernmentPurchasesCommand(1, 1, 1001, Staples)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new SetGovernmentPurchasesCommand(1, 1, -1, Staples)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new SetGovernmentPurchasesCommand(1, 1, 100, 1 << (Goods.Iron - 1))));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new SetGovernmentPurchasesCommand(1, 1, 100, -1)));
        Assert.Equal(SimReject.NotAuthorized, sim.Validate(new SetGovernmentPurchasesCommand(2, 1, 100, Staples)));
        Assert.Equal(SimReject.UnknownTarget, sim.Validate(new SetGovernmentPurchasesCommand(1, 99, 100, Staples)));
        Assert.Equal(SimReject.UnknownController, sim.Validate(new SetGovernmentPurchasesCommand(77, 1, 100, Staples)));
    }

    [Fact]
    public void PurchasesChangeThePolicyViewAndTheStateHash()
    {
        Simulation a = Create(4);
        Simulation b = Create(4);
        b.RunTick(new SimInput[] { new SetGovernmentPurchasesCommand(1, 1, 250, Staples) });
        a.RunTick(Array.Empty<SimInput>());
        CountryInfo country = b.Countries()[0];
        Assert.Equal(250, country.PurchaseBudgetPermille);
        Assert.Equal(Staples, country.PurchaseGoodsMask);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }

    [Fact]
    public void PublicPurchasesFeedHouseholdsInKind()
    {
        Simulation none = Create(17);
        Simulation fed = Create(17);
        none.RunTick(PolicyForAll(0, 0, tax: 3000));
        fed.RunTick(PolicyForAll(1000, Staples, tax: 3000));
        long bought = 0;
        for (int tick = 1; tick < 720; tick++)
        {
            none.RunTick(Array.Empty<SimInput>());
            fed.RunTick(Array.Empty<SimInput>());
            bought += fed.Economy.Markets.SelectMany(m => m.Goods).Sum(g => g.GovBought.Milli);
        }
        Assert.True(bought > 0);
        long Stocks(Simulation s) => s.Economy.StockTotals.Sum(q => q.Milli);
        Assert.Empty(fed.Audit.Violations);
        Assert.Equal(none.Audit.Minted, fed.Audit.Minted);
        Assert.NotEqual(Stocks(none), Stocks(fed));
    }

    private sealed class MarketComparer : System.Collections.Generic.IEqualityComparer<MarketSnapshot>
    {
        public bool Equals(MarketSnapshot x, MarketSnapshot y) => x.CountryId == y.CountryId && x.Goods.SequenceEqual(y.Goods);

        public int GetHashCode(MarketSnapshot obj) => obj.CountryId;
    }
}
