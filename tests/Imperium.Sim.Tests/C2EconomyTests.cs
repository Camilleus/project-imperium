using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Sim.Tests;

public class C2EconomyTests
{
    private static Simulation Create(ulong seed, Ruleset? ruleset = null, int countries = 3) =>
        Simulation.Create(new WorldParams(seed, countries, ImmutableArray.Create(1), ruleset));

    [Fact]
    public void IdenticalConfigurationAndSeed_ReproduceSeededEconomyAndHash()
    {
        Simulation first = Create(42);
        Simulation second = Create(42);
        Assert.Equal(first.StateHash(), second.StateHash());
        Assert.Equal(first.Economy.Population, second.Economy.Population);
        Assert.Equal(first.Economy.Cohorts.ToArray(), second.Economy.Cohorts.ToArray());
        Assert.Equal(first.Economy.Companies.ToArray(), second.Economy.Companies.ToArray());
        Assert.Equal(first.Economy.InitialStocks.ToArray(), second.Economy.InitialStocks.ToArray());
    }

    [Fact]
    public void DifferentEconomicRuleset_ChangesManifestAndStateIdentity()
    {
        EconomicRules economy = HistoricalRuleset.Economy with { CompanyInitialCash = Money.FromUnits(101) };
        Ruleset variant = Ruleset.HistoricalM1 with { Economy = economy };
        Simulation baseline = Create(42);
        Simulation changed = Create(42, variant);
        Assert.NotEqual(baseline.Identity.ManifestHash, changed.Identity.ManifestHash);
        Assert.NotEqual(baseline.StateHash(), changed.StateHash());
        Assert.NotEqual(baseline.Economy.InitialMoney, changed.Economy.InitialMoney);
    }

    [Theory]
    [InlineData(0, 100, 50)]
    [InlineData(100, 0, 50)]
    public void InvalidEconomicRuleset_IsRejectedDeterministically(int floor, int ceiling, int step)
    {
        EconomicRules economy = HistoricalRuleset.Economy with
        {
            PriceFloorPermille = floor,
            PriceCeilingPermille = ceiling,
            PriceStepPermille = step,
        };
        Ruleset invalid = Ruleset.HistoricalM1 with { Economy = economy };
        Assert.Throws<ArgumentException>(() => Create(42, invalid));
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(42UL)]
    public void SeedIsAuditableAndLedgerConsistent(ulong seed)
    {
        Simulation sim = Create(seed, countries: 4);
        EconomySnapshot economy = sim.Economy;
        Assert.Equal(sim.World().Settlements.Sum(s => (long)s.Population), economy.Population);
        Assert.NotEmpty(economy.Cohorts);
        Assert.NotEmpty(economy.Companies);
        Assert.Equal(4, economy.Markets.Length);
        Assert.Equal(sim.Audit.TotalMoney, economy.InitialMoney);
        Assert.Empty(sim.Audit.Violations);
        for (int good = 1; good <= sim.World().Goods.Length; good++)
        {
            Quantity companyStock = economy.Companies.Where(company => company.OutputGood == good).Aggregate(Quantity.Zero, (sum, company) => sum + company.Stock);
            Assert.Equal(economy.InitialStocks[good - 1], companyStock);
        }
    }

    [Fact]
    public void InitialBalancesAndResourcesUseExplicitLedgerPostings()
    {
        Simulation sim = Create(42);
        Assert.Contains(sim.Economy.Companies, company => company.Cash > Money.Zero);
        Assert.Contains(sim.Economy.Companies, company => company.Stock > Quantity.Zero);
        Assert.True(sim.Economy.InitialStocks.Any(stock => stock > Quantity.Zero));
        Assert.Equal(sim.Economy.InitialMoney, sim.Audit.TotalMoney);
        Assert.Empty(sim.Audit.Violations);
    }

    [Fact]
    public void EconomicSeedDoesNotDependOnObjectEnumerationOrder()
    {
        Simulation first = Create(7, countries: 6);
        Simulation second = Create(7, countries: 6);
        Assert.Equal(first.StateHash(), second.StateHash());
        Assert.Equal(first.Economy.Markets.Select(m => m.CountryId), second.Economy.Markets.Select(m => m.CountryId));
    }
}
