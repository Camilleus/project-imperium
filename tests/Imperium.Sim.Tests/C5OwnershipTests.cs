using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim.Economy;

namespace Imperium.Sim.Tests;

public class C5OwnershipTests
{
    private static EconomicRules EliteOwned(EconomicRules? baseRules = null) =>
        (baseRules ?? HistoricalRuleset.Economy) with { Ownership = OwnershipRules.Default with { Initial = InitialOwnership.CohortOfKind, OwnerCohortKind = 2 } };

    private static Simulation Create(ulong seed, EconomicRules? economy = null) =>
        Simulation.Create(new WorldParams(seed, 3, ImmutableArray.Create(1), economy is null ? null : Ruleset.HistoricalM1 with { Economy = economy }));

    private static void Run(Simulation sim, int ticks)
    {
        for (int i = 0; i < ticks; i++) sim.RunTick(Array.Empty<SimInput>());
    }

    [Fact]
    public void DefaultRulesetAssignsNoPrivateStakesAndNoClassOwnsCapital()
    {
        Simulation sim = Create(42);
        Assert.Equal(InitialOwnership.StateHeld, HistoricalRuleset.Economy.Ownership.Initial);
        Assert.Empty(sim.Economy.Stakes);
    }

    [Fact]
    public void CohortOwnershipIsExplicitAndCoversEveryCompanyOfTheCountry()
    {
        Simulation sim = Create(42, EliteOwned());
        EconomySnapshot economy = sim.Economy;
        Assert.Equal(economy.Companies.Length, economy.Stakes.Length);
        foreach (StakeSnapshot stake in economy.Stakes)
        {
            Assert.Equal(1000, stake.SharePermille);
            Assert.Equal(AccountKind.Cohort, stake.Owner.Kind);
            CohortSnapshot owner = economy.Cohorts.Single(c => c.Id == stake.Owner.Id);
            CompanySnapshot company = economy.Companies.Single(c => c.Id == stake.CompanyId);
            Assert.Equal(2, owner.KindIndex);
            Assert.Equal(company.CountryId, owner.CountryId);
        }
    }

    [Fact]
    public void DividendsFollowOwnershipNotSocialClass()
    {
        Simulation stateHeld = Create(42);
        Simulation eliteOwned = Create(42, EliteOwned());
        Run(stateHeld, 120);
        Run(eliteOwned, 120);
        long eliteStateHeld = stateHeld.Economy.Cohorts.Where(c => c.KindIndex == 2).Sum(c => c.Cash.Milli);
        long eliteOwner = eliteOwned.Economy.Cohorts.Where(c => c.KindIndex == 2).Sum(c => c.Cash.Milli);
        Assert.NotEqual(eliteStateHeld, eliteOwner);
        Money treasuryStateHeld = stateHeld.Countries().Aggregate(Money.Zero, (sum, c) => sum + c.Treasury);
        Money treasuryEliteOwned = eliteOwned.Countries().Aggregate(Money.Zero, (sum, c) => sum + c.Treasury);
        Assert.NotEqual(treasuryStateHeld, treasuryEliteOwned);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DividendsAndCapitalInjectionsConserveMoney(bool eliteOwned)
    {
        Simulation sim = Create(5, eliteOwned ? EliteOwned() : null);
        Money minted = sim.Audit.Minted;
        Money total = sim.Audit.TotalMoney;
        for (int tick = 0; tick < 720; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            Assert.Equal(total, sim.Audit.TotalMoney);
        }
        Assert.Equal(minted, sim.Audit.Minted);
        Assert.Empty(sim.Audit.Violations);
        Assert.Contains(sim.EconomyFlows.Countries, flow => flow.Dividends > Money.Zero || flow.CapitalInjection > Money.Zero || flow.Wages > Money.Zero);
    }

    [Fact]
    public void ZeroPayoutPaysNoDividends()
    {
        EconomicRules none = EliteOwned() with { Ownership = EliteOwned().Ownership with { PayoutPermille = 0 } };
        Simulation sim = Create(42, none);
        for (int tick = 0; tick < 200; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            Assert.All(sim.EconomyFlows.Countries, flow => Assert.Equal(Money.Zero, flow.Dividends));
        }
    }

    [Fact]
    public void UnknownOwnerCohortKindIsRejected()
    {
        EconomicRules invalid = HistoricalRuleset.Economy with { Ownership = new OwnershipRules(InitialOwnership.CohortOfKind, 9, 5, 500) };
        Assert.Throws<ArgumentException>(() => Create(1, invalid));
    }

    [Fact]
    public void OwnershipChangesWorldIdentity()
    {
        Assert.NotEqual(Create(1).Identity.ManifestHash, Create(1, EliteOwned()).Identity.ManifestHash);
        Assert.NotEqual(Create(1).StateHash(), Create(1, EliteOwned()).StateHash());
    }
}
