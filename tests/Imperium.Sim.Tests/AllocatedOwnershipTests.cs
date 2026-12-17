using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Sim.Economy;

namespace Imperium.Sim.Tests;

public class AllocatedOwnershipTests
{
    private static EconomicRules Rules(params OwnerShareRule[] allocation) =>
        HistoricalRuleset.Economy with { Ownership = OwnershipRules.Default with { Initial = InitialOwnership.Allocated, Allocation = allocation.ToImmutableArray() } };

    private static Simulation Create(EconomicRules economy, ulong seed = 5) =>
        Simulation.Create(new WorldParams(seed, 4, ImmutableArray.Create(1), Ruleset.HistoricalM1 with { Economy = economy }));

    [Fact]
    public void RulesSplitEveryCompanyAndKeepTheRemainderWithTheTreasury()
    {
        Simulation sim = Create(Rules(new OwnerShareRule(2, 600, 2, 2), new OwnerShareRule(1, 150, 1, 1)));
        EconomySnapshot economy = sim.Economy;
        Assert.NotEmpty(economy.Stakes);
        foreach (var group in economy.Stakes.GroupBy(s => s.CompanyId))
        {
            CompanySnapshot company = economy.Companies.Single(c => c.Id == group.Key);
            Assert.Equal(750, group.Sum(s => s.SharePermille));
            foreach (StakeSnapshot stake in group)
            {
                Assert.Equal(AccountKind.Cohort, stake.Owner.Kind);
                CohortSnapshot owner = economy.Cohorts.Single(c => c.Id == stake.Owner.Id);
                Assert.Equal(company.CountryId, owner.CountryId);
                Assert.Contains(owner.KindIndex, new[] { 1, 2 });
            }
        }
    }

    [Fact]
    public void SmallPoolConcentratesOwnershipInFewAccountsPerCountry()
    {
        Simulation sim = Create(Rules(new OwnerShareRule(2, 900, 2, 2)));
        EconomySnapshot economy = sim.Economy;
        foreach (var country in economy.Stakes.GroupBy(s => economy.Companies.Single(c => c.Id == s.CompanyId).CountryId))
            Assert.Equal(2, country.Select(s => s.Owner).Distinct().Count());
    }

    [Fact]
    public void LargePoolSpreadsOwnershipOverManyAccounts()
    {
        EconomySnapshot economy = Create(Rules(new OwnerShareRule(0, 500, 3, 0))).Economy;
        Assert.True(economy.Stakes.Select(s => s.Owner).Distinct().Count() > 8);
    }

    [Fact]
    public void AllocatedWorldRunsCleanAndChangesTheIdentity()
    {
        EconomicRules economy = Rules(new OwnerShareRule(2, 700, 2, 2), new OwnerShareRule(0, 100, 2, 0));
        Simulation sim = Create(economy);
        Assert.NotEqual(Create(HistoricalRuleset.Economy).Identity.ManifestHash, sim.Identity.ManifestHash);
        Assert.Equal(sim.Identity.ManifestHash, Create(economy).Identity.ManifestHash);
        for (int tick = 1; tick <= 2 * 360; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            if (tick % 30 == 0) Assert.Empty(sim.Audit.Violations);
        }
    }

    [Fact]
    public void StateHeldIdentityIsIndependentOfTheAllocationTable()
    {
        EconomicRules withTable = HistoricalRuleset.Economy with { Ownership = OwnershipRules.Default with { Allocation = ImmutableArray.Create(new OwnerShareRule(2, 100, 1, 0)) } };
        Assert.Equal(Create(HistoricalRuleset.Economy).Identity.ManifestHash, Create(withTable).Identity.ManifestHash);
    }

    [Theory]
    [InlineData(5, 500, 1, 0)]
    [InlineData(2, 0, 1, 0)]
    [InlineData(2, 500, 0, 0)]
    [InlineData(2, 500, 3, 2)]
    public void InvalidRulesAreRejected(int kind, int share, int holders, int pool) =>
        Assert.Throws<ArgumentException>(() => Create(Rules(new OwnerShareRule(kind, share, holders, pool))));

    [Fact]
    public void SharesOverOneThousandAreRejected() =>
        Assert.Throws<ArgumentException>(() => Create(Rules(new OwnerShareRule(0, 600, 1, 0), new OwnerShareRule(1, 500, 1, 0))));
}
