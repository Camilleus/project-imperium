using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Sim.Tests;

public class C3ProductionTests
{
    private static Simulation Create(ulong seed, Ruleset? ruleset = null) =>
        Simulation.Create(new WorldParams(seed, 3, ImmutableArray.Create(1), ruleset));

    [Fact]
    public void ProductionPostsWagesInputsAndOutputsThroughTheLedger()
    {
        Simulation sim = Create(42);
        sim.RunTick(Array.Empty<SimInput>());
        EconomyFlowSnapshot flows = sim.EconomyFlows;
        Assert.True(flows.Wages > Money.Zero);
        Assert.True(flows.Produced.Any(quantity => quantity > Quantity.Zero));
        Assert.True(flows.Consumed.Any(quantity => quantity > Quantity.Zero));
        Assert.Empty(sim.Audit.Violations);
    }

    [Fact]
    public void InsufficientInputsCannotCreateAProcessedOutput()
    {
        EconomicRules historical = HistoricalRuleset.Economy;
        RecipeDefinition bread = historical.Recipes[0] with
        {
            Inputs = ImmutableArray.Create(new RecipeInput(Goods.Wine, Quantity.FromUnits(1))),
        };
        EconomicRules rules = historical with { Recipes = historical.Recipes.SetItem(0, bread) };
        Simulation sim = Create(42, Ruleset.HistoricalM1 with { Economy = rules });
        sim.RunTick(Array.Empty<SimInput>());
        Assert.Equal(Quantity.Zero, sim.EconomyFlows.Produced[Goods.Bread - 1]);
        Assert.Empty(sim.Audit.Violations);
    }

    [Fact]
    public void EmploymentNeverExceedsJobsOrWorkforce()
    {
        Simulation sim = Create(42);
        for (int tick = 0; tick < 20; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            EconomySnapshot economy = sim.Economy;
            Assert.All(economy.Companies, company => Assert.InRange(company.Employed, 0, company.Jobs));
            foreach (var group in economy.Cohorts.GroupBy(cohort => cohort.SettlementId))
            {
                Assert.True(group.Sum(cohort => cohort.Employed) <= group.Sum(cohort => cohort.Population));
            }
            Assert.Empty(sim.Audit.Violations);
        }
    }

    [Fact]
    public void RepeatedProductionRunsHaveTheSameStateHash()
    {
        Simulation first = Create(42);
        Simulation second = Create(42);
        for (int tick = 0; tick < 30; tick++)
        {
            first.RunTick(Array.Empty<SimInput>());
            second.RunTick(Array.Empty<SimInput>());
        }
        Assert.Equal(first.StateHash(), second.StateHash());
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(777UL)]
    public void MultipleSeedsRemainReproducible(ulong seed)
    {
        Simulation first = Create(seed);
        Simulation second = Create(seed);
        for (int tick = 0; tick < 10; tick++)
        {
            first.RunTick(Array.Empty<SimInput>());
            second.RunTick(Array.Empty<SimInput>());
        }
        Assert.Equal(first.StateHash(), second.StateHash());
        Assert.Equal(first.EconomyFlows.Wages, second.EconomyFlows.Wages);
        Assert.Equal(first.EconomyFlows.Produced.ToArray(), second.EconomyFlows.Produced.ToArray());
        Assert.Equal(first.EconomyFlows.Consumed.ToArray(), second.EconomyFlows.Consumed.ToArray());
    }
}
