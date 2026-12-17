using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;

namespace Imperium.Sim.Tests;

/// <summary>Independent acceptance checks for the M1.C economy (TEON-0156): reported flows against real balances, closed-country money, productive hiring and long-run sanity.</summary>
public class EconomyAcceptanceTests
{
    private static Simulation Create(ulong seed, EconomicRules? economy = null, params int[] players) =>
        Simulation.Create(new WorldParams(seed, 4, players.Length == 0 ? ImmutableArray.Create(1, 2, 3, 4) : players.ToImmutableArray(), economy is null ? null : Ruleset.HistoricalM1 with { Economy = economy }));

    private static Money Treasury(Simulation sim, int country) => sim.Countries().Single(c => c.Id == country).Treasury;

    private static Money CountryMoney(Simulation sim, int country)
    {
        EconomySnapshot e = sim.Economy;
        Money total = Treasury(sim, country);
        foreach (CohortSnapshot c in e.Cohorts) if (c.CountryId == country) total += c.Cash;
        foreach (CompanySnapshot c in e.Companies) if (c.CountryId == country) total += c.Cash;
        return total;
    }

    [Theory]
    [InlineData(3UL, 0, 1000)]
    [InlineData(3UL, 2500, 400)]
    [InlineData(11UL, 4000, 1000)]
    public void TreasuryBalanceChangeEqualsTheReportedFlowsEveryTick(ulong seed, int taxBasisPoints, int spendingPermille)
    {
        Simulation sim = Create(seed);
        var commands = new SimInput[8];
        for (int c = 1; c <= 4; c++)
        {
            commands[(c - 1) * 2] = new SetTaxRateCommand(c, c, taxBasisPoints);
            commands[(c - 1) * 2 + 1] = new SetPublicSpendingCommand(c, c, spendingPermille);
        }
        for (int tick = 0; tick < 240; tick++)
        {
            Money[] before = Enumerable.Range(1, 4).Select(c => Treasury(sim, c)).ToArray();
            sim.RunTick(tick == 0 ? commands : Array.Empty<SimInput>());
            for (int c = 1; c <= 4; c++)
            {
                CountryFlowSnapshot flow = sim.EconomyFlows.Countries[c - 1];
                Money expected = flow.Tax + flow.TreasuryDividends - flow.PublicSpending - flow.TreasuryInjected;
                Assert.Equal(expected, Treasury(sim, c) - before[c - 1]);
            }
        }
    }

    [Fact]
    public void EveryCountryIsAClosedMoneySystemBecauseThereIsNoTrade()
    {
        Simulation sim = Create(5);
        Money[] start = Enumerable.Range(1, 4).Select(c => CountryMoney(sim, c)).ToArray();
        for (int tick = 0; tick < 720; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            for (int c = 1; c <= 4; c++) Assert.Equal(start[c - 1], CountryMoney(sim, c));
        }
        Assert.Empty(sim.Audit.Violations);
        Assert.Equal(sim.Audit.Minted - sim.Audit.Burned, sim.Audit.TotalMoney);
    }

    [Fact]
    public void HiringNeverExceedsWhatTheFirmCanTurnIntoOutput()
    {
        EconomicRules scarce = HistoricalRuleset.Economy with { RawCapacityPerRichness = HistoricalRuleset.Economy.RawCapacityPerRichness.MulRatio(1, 4) };
        Simulation sim = Create(7, scarce);
        long paidBeyondCapacityMilli = 0;
        for (int tick = 0; tick < 900; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            foreach (CompanySnapshot company in sim.Economy.Companies)
            {
                long usefulMilli = company.RecipeId == 0
                    ? company.Capacity.Milli
                    : company.Capacity.Milli / scarce.Recipes[company.RecipeId - 1].OutputAmount.Milli * scarce.Recipes[company.RecipeId - 1].LabourPerBatch.Milli;
                paidBeyondCapacityMilli += Math.Max(0, (long)company.Employed * Quantity.Scale - usefulMilli);
            }
        }
        Assert.Equal(0, paidBeyondCapacityMilli);
        Assert.Contains(sim.Economy.Companies, c => c.RecipeId == 0 && c.Employed > 0);
    }

    [Fact]
    public void EmploymentNeverExceedsTheWorkforceAndCohortStateStaysInRange()
    {
        Simulation sim = Create(9);
        int permille = sim.Ruleset.Economy!.Labour.WorkforcePermille;
        for (int tick = 0; tick < 1080; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            foreach (CohortSnapshot c in sim.Economy.Cohorts)
            {
                Assert.InRange(c.Employed, 0, c.Population * permille / 1000);
                Assert.InRange(c.NeedSatisfactionPermille, 0, 1000);
                Assert.True(c.Population >= 0);
                Assert.True(c.Cash >= Money.Zero);
            }
        }
    }

    [Fact]
    public void AHundredYearsStayFiniteAndLedgerCleanForOneWorld()
    {
        Simulation sim = Create(4);
        long start = sim.Economy.Population;
        for (int year = 1; year <= 100; year++)
        {
            for (int day = 0; day < 360; day++) sim.RunTick(Array.Empty<SimInput>());
            Assert.Empty(sim.Audit.Violations);
            Assert.InRange(sim.Economy.Population, 0, start * 5);
        }
        Assert.Equal(sim.Audit.Minted - sim.Audit.Burned, sim.Audit.TotalMoney);
    }

    [Fact]
    public void ExtremeRatesNeverProduceNegativePopulationOrBrokenCarry()
    {
        DemographyRules extinction = new(0, 1000, 1000, 1000, 1000);
        Simulation dying = Create(2, HistoricalRuleset.Economy with { Demography = extinction });
        long previous = dying.Economy.Population;
        for (int month = 0; month < 120; month++)
        {
            for (int day = 0; day < 30; day++) dying.RunTick(Array.Empty<SimInput>());
            long now = dying.Economy.Population;
            Assert.InRange(now, 0, previous);
            previous = now;
        }
        Assert.Equal(0, previous);

        DemographyRules boom = new(1000, 0, 0, 1000, 1);
        Simulation growing = Create(2, HistoricalRuleset.Economy with { Demography = boom });
        long start = growing.Economy.Population;
        for (int month = 0; month < 60; month++)
        {
            for (int day = 0; day < 30; day++) growing.RunTick(Array.Empty<SimInput>());
        }
        // 100% a year compounded monthly for five years: (1 + 1/12)^60 is about 121.7
        Assert.InRange(growing.Economy.Population, start * 100, start * 125);
        Assert.Empty(growing.Audit.Violations);
    }

    [Fact]
    public void AnEconomyWithNoPublicSpendingAndNoTaxStillConservesMoney()
    {
        Simulation sim = Create(6);
        var commands = new SimInput[8];
        for (int c = 1; c <= 4; c++)
        {
            commands[(c - 1) * 2] = new SetTaxRateCommand(c, c, 0);
            commands[(c - 1) * 2 + 1] = new SetPublicSpendingCommand(c, c, 0);
        }
        sim.RunTick(commands);
        for (int tick = 0; tick < 1440; tick++) sim.RunTick(Array.Empty<SimInput>());
        Assert.Empty(sim.Audit.Violations);
        Assert.Equal(sim.Audit.Minted - sim.Audit.Burned, sim.Audit.TotalMoney);
        for (int c = 1; c <= 4; c++) Assert.Equal(Money.Zero, sim.EconomyFlows.Countries[c - 1].Tax);
    }
}
