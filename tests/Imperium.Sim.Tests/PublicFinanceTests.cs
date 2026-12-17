using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;

namespace Imperium.Sim.Tests;

public class PublicFinanceTests
{
    private static Simulation Create(ulong seed = 42, params int[] players) =>
        Simulation.Create(new WorldParams(seed, 3, players.Length == 0 ? ImmutableArray.Create(1) : players.ToImmutableArray()));

    private static void Run(Simulation sim, int ticks, params SimCommand[] first)
    {
        sim.RunTick(first);
        for (int i = 1; i < ticks; i++) sim.RunTick(Array.Empty<SimInput>());
    }

    private static Money Households(Simulation sim, int country) =>
        sim.Economy.Cohorts.Where(c => c.CountryId == country).Aggregate(Money.Zero, (sum, c) => sum + c.Cash);

    private static Money TaxRevenue(Simulation sim, int country, int ticks)
    {
        Money total = Money.Zero;
        for (int i = 0; i < ticks; i++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            total += sim.EconomyFlows.Countries[country - 1].Tax;
        }
        return total;
    }

    [Fact]
    public void TaxRevenueIsProportionalToTheRateAndOnlyFromWages()
    {
        Simulation none = Create();
        Simulation some = Create();
        Simulation more = Create();
        none.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 0) });
        some.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 1000) });
        more.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 3000) });
        Assert.Equal(Money.Zero, none.EconomyFlows.Countries[0].Tax);
        Money first = some.EconomyFlows.Countries[0].Tax;
        Assert.True(first > Money.Zero);
        Assert.True(more.EconomyFlows.Countries[0].Tax > first);
        Assert.Equal(Money.Zero, TaxRevenue(none, 1, 60));
        Assert.True(TaxRevenue(more, 1, 60) > TaxRevenue(some, 1, 60));
        Assert.Empty(more.Audit.Violations);
        Assert.Equal(none.Audit.Minted, more.Audit.Minted);
    }

    [Fact]
    public void TaxPolicyOfOneCountryDoesNotChangeAnother()
    {
        Simulation low = Create();
        Simulation high = Create();
        Run(low, 180, new SetTaxRateCommand(1, 1, 0));
        Run(high, 180, new SetTaxRateCommand(1, 1, 3000));
        Assert.Equal(low.Countries()[1], high.Countries()[1]);
        Assert.NotEqual(low.Countries()[0], high.Countries()[0]);
    }

    [Fact]
    public void SpendingPaysTheTreasuryBackToHouseholds()
    {
        Simulation hoard = Create();
        Simulation spend = Create();
        Run(hoard, 180, new SetTaxRateCommand(1, 1, 3000), new SetPublicSpendingCommand(1, 1, 0));
        Run(spend, 180, new SetTaxRateCommand(1, 1, 3000), new SetPublicSpendingCommand(1, 1, 1000));
        Assert.True(spend.Countries()[0].Treasury < hoard.Countries()[0].Treasury);
        Assert.True(Households(spend, 1) > Households(hoard, 1));
    }

    [Fact]
    public void HoardingTheTreasuryStarvesTheEconomyOfCirculatingMoney()
    {
        Simulation hoard = Create();
        Simulation spend = Create();
        Run(hoard, 180, new SetPublicSpendingCommand(1, 1, 0));
        Run(spend, 180, new SetPublicSpendingCommand(1, 1, 1000));
        long hoardJobs = hoard.Economy.Cohorts.Where(c => c.CountryId == 1).Sum(c => (long)c.Employed);
        long spendJobs = spend.Economy.Cohorts.Where(c => c.CountryId == 1).Sum(c => (long)c.Employed);
        Assert.True(spendJobs > hoardJobs);
    }

    [Fact]
    public void ZeroSpendingNeverPaysPublicSpending()
    {
        Simulation sim = Create();
        sim.RunTick(new SimInput[] { new SetPublicSpendingCommand(1, 1, 0) });
        for (int tick = 0; tick < 120; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            Assert.Equal(Money.Zero, sim.EconomyFlows.Countries[0].PublicSpending);
        }
    }

    [Theory]
    [InlineData(1, 1, 0, SimReject.None)]
    [InlineData(1, 1, 1000, SimReject.None)]
    [InlineData(1, 1, -1, SimReject.OutOfRange)]
    [InlineData(1, 1, 1001, SimReject.OutOfRange)]
    [InlineData(1, 2, 500, SimReject.NotAuthorized)]
    [InlineData(2, 1, 500, SimReject.NotAuthorized)]
    [InlineData(0, 1, 500, SimReject.UnknownController)]
    [InlineData(1, 9, 500, SimReject.UnknownTarget)]
    public void SetPublicSpendingValidatesLikeEveryCommand(int issuer, int country, int permille, SimReject expected)
    {
        Simulation sim = Create();
        Assert.Equal(expected, sim.Validate(new SetPublicSpendingCommand(issuer, country, permille)));
    }

    [Fact]
    public void SpendingPolicyIsPartOfTheStateHash()
    {
        Simulation a = Create();
        Simulation b = Create();
        a.RunTick(new SimInput[] { new SetPublicSpendingCommand(1, 1, 200) });
        b.RunTick(Array.Empty<SimInput>());
        Assert.Equal(200, a.Countries()[0].PublicSpendingPermille);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }

    [Fact]
    public void FlowsReportTheLastTickByCountry()
    {
        Simulation sim = Create();
        sim.RunTick(Array.Empty<SimInput>());
        Assert.Equal(3, sim.EconomyFlows.Countries.Length);
        Assert.Equal(sim.EconomyFlows.Wages, sim.EconomyFlows.Countries.Aggregate(Money.Zero, (sum, flow) => sum + flow.Wages));
        Assert.True(sim.EconomyFlows.Countries[0].Tax > Money.Zero);
    }
}
