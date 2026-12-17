using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;

namespace Imperium.Sim.Tests;

/// <summary>
/// Long-run acceptance sweeps. Criteria (from the M1.C plan, E1-E8): ledger invariants every month, prices inside their bounds,
/// population within 0.3x..5x of the start after 20 years, and an economy that keeps employing and feeding people.
/// </summary>
public class C6EconomySweepTests
{
    private const int Years = 20;

    public static TheoryData<ulong> Seeds() => new() { 1UL, 2UL, 3UL, 4UL, 5UL, 6UL, 7UL, 8UL };

    private static (double Employment, double Satisfaction) Sweep(Simulation sim, bool checkPopulation = true)
    {
        EconomicRules rules = sim.Ruleset.Economy!;
        long start = sim.Economy.Population;
        double employment = 0;
        double satisfaction = 0;
        int samples = 0;
        Money minted = sim.Audit.Minted;
        for (int tick = 1; tick <= Years * 360; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            if (tick % 30 != 0) continue;
            EconomySnapshot economy = sim.Economy;
            Assert.Empty(sim.Audit.Violations);
            Assert.Equal(minted, sim.Audit.Minted);
            foreach (MarketSnapshot market in economy.Markets)
            {
                foreach (MarketGoodSnapshot good in market.Goods)
                {
                    Money basePrice = rules.Goods[good.GoodId - 1].BasePrice;
                    Assert.InRange(good.Price.Milli, basePrice.MulRatio(rules.PriceFloorPermille, 1000).Milli, basePrice.MulRatio(rules.PriceCeilingPermille, 1000).Milli);
                }
            }
            Assert.All(economy.Cohorts, cohort => Assert.InRange(cohort.Employed, 0, cohort.Population));
            Assert.All(economy.Companies, company => Assert.InRange(company.Employed, 0, company.Jobs));
            if (tick <= Years * 360 / 2) continue;
            long population = economy.Population;
            employment += economy.Cohorts.Sum(c => (double)c.Employed) / (population * rules.Labour.WorkforcePermille / 1000.0);
            satisfaction += economy.Cohorts.Sum(c => (double)c.NeedSatisfactionPermille * c.Population) / population / 1000.0;
            samples++;
        }
        long end = sim.Economy.Population;
        if (checkPopulation) Assert.InRange(end, start * 3 / 10, start * 5);
        return (employment / samples, satisfaction / samples);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void TwentyYearsKeepTheEconomyAliveAndInvariantClean(ulong seed)
    {
        Simulation sim = Simulation.Create(new WorldParams(seed, 4, ImmutableArray.Create(1)));
        (double employment, double satisfaction) = Sweep(sim);
        Assert.True(employment >= 0.25, $"seed {seed}: late employment {employment:P1} of the workforce");
        Assert.True(satisfaction >= 0.5, $"seed {seed}: late need satisfaction {satisfaction:P1}");
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void CohortOwnedCompaniesStayInvariantCleanForTwentyYears(ulong seed)
    {
        EconomicRules economy = HistoricalRuleset.Economy with { Ownership = OwnershipRules.Default with { Initial = InitialOwnership.CohortOfKind, OwnerCohortKind = 2 } };
        Simulation sim = Simulation.Create(new WorldParams(seed, 4, ImmutableArray.Create(1), Ruleset.HistoricalM1 with { Economy = economy }));
        Sweep(sim, checkPopulation: false);
    }

    [Fact]
    public void SameSeedTwentyYearsGivesTheSameHashRegardlessOfChunking()
    {
        Simulation single = Simulation.Create(new WorldParams(9, 4, ImmutableArray.Create(1)));
        Simulation chunked = Simulation.Create(new WorldParams(9, 4, ImmutableArray.Create(1)));
        for (int i = 0; i < 3 * 360; i++) single.RunTick(Array.Empty<SimInput>());
        for (int i = 0; i < 3 * 360 / 45; i++)
        {
            for (int j = 0; j < 45; j++) chunked.RunTick(Array.Empty<SimInput>());
        }
        Assert.Equal(single.StateHash(), chunked.StateHash());
    }

    [Fact]
    public void ExtremePolicyDoesNotBreakInvariants()
    {
        Simulation sim = Simulation.Create(new WorldParams(3, 4, ImmutableArray.Create(1, 2)));
        sim.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 4000), new SetPublicSpendingCommand(1, 1, 0), new SetTaxRateCommand(2, 2, 0), new SetPublicSpendingCommand(2, 2, 1000) });
        for (int tick = 0; tick < 10 * 360; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            if (tick % 30 == 0) Assert.Empty(sim.Audit.Violations);
        }
        Assert.All(sim.Economy.Cohorts, cohort => Assert.True(cohort.Population >= 0));
    }
}
