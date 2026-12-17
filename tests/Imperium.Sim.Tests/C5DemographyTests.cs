using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;

namespace Imperium.Sim.Tests;

public class C5DemographyTests
{
    private static Simulation Create(ulong seed, EconomicRules? economy = null) =>
        Simulation.Create(new WorldParams(seed, 3, ImmutableArray.Create(1), economy is null ? null : Ruleset.HistoricalM1 with { Economy = economy }));

    private static void Run(Simulation sim, int ticks)
    {
        for (int i = 0; i < ticks; i++) sim.RunTick(Array.Empty<SimInput>());
    }

    [Fact]
    public void PopulationChangesOnlyAtMonthBoundaries()
    {
        Simulation sim = Create(42);
        long start = sim.Economy.Population;
        for (int tick = 1; tick < 30; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            Assert.Equal(start, sim.Economy.Population);
        }
        sim.RunTick(Array.Empty<SimInput>());
        Assert.NotEqual(start, sim.Economy.Population);
    }

    [Fact]
    public void NeedSatisfactionStaysWithinZeroToOneThousand()
    {
        Simulation sim = Create(7);
        for (int tick = 0; tick < 400; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            Assert.All(sim.Economy.Cohorts, cohort => Assert.InRange(cohort.NeedSatisfactionPermille, 0, 1000));
            Assert.All(sim.Economy.Cohorts, cohort => Assert.True(cohort.Population >= 0));
        }
    }

    [Fact]
    public void WellFedPopulationWithOnlyBirthsGrowsByTheConfiguredRate()
    {
        EconomicRules growth = HistoricalRuleset.Economy with { Demography = new DemographyRules(120, 0, 0, 1000, 1) };
        Simulation sim = Create(42, growth);
        long start = sim.Economy.Population;
        Run(sim, 360);
        long grown = sim.Economy.Population;
        Assert.InRange(grown, start * 105 / 100, start * 115 / 100);
    }

    [Fact]
    public void StarvationShrinksPopulationAndNeverBelowZero()
    {
        EconomicRules famine = HistoricalRuleset.Economy with
        {
            ConsumptionPerPerson = Quantity.FromUnits(1000),
            Demography = new DemographyRules(0, 0, 1000, 1000, 1000),
        };
        Simulation sim = Create(42, famine);
        long start = sim.Economy.Population;
        Run(sim, 360 * 3);
        long end = sim.Economy.Population;
        Assert.True(end < start / 2);
        Assert.All(sim.Economy.Cohorts, cohort => Assert.True(cohort.Population >= 0));
    }

    [Fact]
    public void DemographyMovesPeopleNeverMoney()
    {
        Simulation sim = Create(42);
        Money minted = sim.Audit.Minted;
        Run(sim, 400);
        Assert.Equal(minted, sim.Audit.Minted);
        Assert.Equal(Money.Zero, sim.Audit.Burned);
        Assert.Empty(sim.Audit.Violations);
    }

    [Fact]
    public void ChunkedAndSingleAdvanceProduceTheSameHashAcrossMonths()
    {
        Simulation a = Create(11);
        Simulation b = Create(11);
        Run(a, 365);
        for (int i = 0; i < 73; i++) Run(b, 5);
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.Economy.Population, b.Economy.Population);
    }

    [Fact]
    public void DemographyRulesAreValidatedAndPartOfWorldIdentity()
    {
        EconomicRules invalid = HistoricalRuleset.Economy with { Demography = new DemographyRules(-1, 30, 80, 100, 600) };
        Assert.Throws<ArgumentException>(() => Create(1, invalid));
        EconomicRules changed = HistoricalRuleset.Economy with { Demography = DemographyRules.Default with { BirthPermillePerYear = 46 } };
        Assert.NotEqual(Create(1).Identity.ManifestHash, Create(1, changed).Identity.ManifestHash);
    }
}
