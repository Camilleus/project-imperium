using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;
using Imperium.Host.AI;

namespace Imperium.Host.Tests;

public sealed class AIEconomyCompatTests
{
    private const int Days = 360 * 4;
    private static SimHost NewHost(ulong seed = 42) => new(new NewWorldOptions(seed, 4, ImmutableArray.Create(new ControllerId(1), new ControllerId(2))));

    private sealed record Outcome(ulong Hash, int Tax, int MaxTax, long Employed, int Needs, long Treasury, long Commands);

    private static Outcome Run(IAIDecisionPolicy policy, int days = Days, ulong seed = 42)
    {
        SimHost host = NewHost(seed);
        var ai = new AIController(host, new ControllerId(3), new CountryId(3), policy);
        int maxTax = 0;
        for (int day = 0; day < days; day++)
        {
            ai.SubmitDecision();
            host.Advance(1);
            maxTax = Math.Max(maxTax, host.Server.World.Countries[2].TaxBasisPoints);
        }
        CountryEconomyView eco = host.Server.World.Economy!.Countries.Single(c => c.Country == new CountryId(3));
        return new Outcome(host.Server.World.StateHash, host.Server.World.Countries[2].TaxBasisPoints, maxTax, eco.Employed, eco.NeedSatisfactionPermille, eco.TreasuryMilli, host.CommandLog.Count);
    }

    private static AIObservation Observe(int tax, long tick, int needs, long treasury, long wages)
    {
        var economy = new CountryEconomyView(new CountryId(3), 1000, 600, 300, needs, 0, 0, treasury, 1,
            ImmutableArray<CohortView>.Empty, ImmutableArray<MarketGoodView>.Empty, new CountryFlowView(wages, 0, 0, 0, 0, 0));
        var country = new CountryView(new CountryId(3), "C", ControlRelation.Self, treasury, tax);
        return new AIObservation(new ControllerId(3), new CountryId(3), tick, 0, null!, country, economy);
    }

    [Fact]
    public void AIWithoutAGrantCannotCommandAndCannotObserve()
    {
        SimHost host = NewHost();
        host.SubmitSystem(new RegisterController(new ControllerId(9), Imperium.Api.ControllerKind.Ai));
        host.Advance(1);
        var ai = new AIController(host, new ControllerId(9), new CountryId(3), new TaxPolicyAI(1800));

        Assert.Throws<InvalidOperationException>(() => ai.Decide());
        long request = host.Submit(new SetTaxRate(new ControllerId(9), new CountryId(3), 1800));
        long spending = host.Submit(new SetPublicSpending(new ControllerId(9), new CountryId(3), 0));
        host.Advance(1);

        IReadOnlyList<CommandResult> results = host.DrainResults();
        Assert.Contains(results, r => r.RequestId == request && r.Reason == Reject.NotAuthorized);
        Assert.Contains(results, r => r.RequestId == spending && r.Reason == Reject.NotAuthorized);
        Assert.Equal(1000, host.Server.World.Countries[2].TaxBasisPoints);
    }

    [Fact]
    public void AIObservationCarriesOnlyOwnEconomyAndSnapshotIsViewerScoped()
    {
        SimHost host = NewHost();
        host.Advance(5);
        WorldSnapshot snapshot = host.SnapshotFor(new ControllerId(3));
        Assert.Equal(new[] { new CountryId(3) }, snapshot.Economy!.Countries.Select(c => c.Country).ToArray());
        Assert.Equal(4, host.Server.World.Economy!.Countries.Length);

        var policy = new CapturePolicy();
        new AIController(host, new ControllerId(3), new CountryId(3), policy).Decide();
        Assert.Equal(new CountryId(3), policy.Observation!.OwnEconomy!.Country);
        Assert.Equal(host.Server.World.Economy.Countries[2].TreasuryMilli, policy.Observation.OwnEconomy.TreasuryMilli);
        Assert.Equal(host.Server.World.Economy.Countries[2].Employed, policy.Observation.OwnEconomy.Employed);
        Assert.DoesNotContain(typeof(EconomyView), typeof(AIObservation).GetProperties().Select(p => p.PropertyType));
    }

    [Fact]
    public void AIOfAnotherCountryCannotChangeThisCountrysSpending()
    {
        SimHost host = NewHost();
        long request = host.Submit(new SetPublicSpending(new ControllerId(4), new CountryId(3), 0));
        host.Advance(1);
        Assert.Contains(host.DrainResults(), r => r.RequestId == request && r.Reason == Reject.NotAuthorized);
        Assert.Equal(1000, host.Server.World.Countries[2].PublicSpendingPermille);
    }

    [Fact]
    public void AdaptivePolicyReactsToEconomyWithBoundedSteps()
    {
        var policy = new AdaptiveTaxPolicyAI();
        Assert.Equal(750, Assert.IsType<SetTaxRate>(policy.Decide(Observe(1000, 30, needs: 500, treasury: 10, wages: 1000)).ProposedCommand).BasisPoints);
        Assert.Equal(1250, Assert.IsType<SetTaxRate>(policy.Decide(Observe(1000, 30, needs: 900, treasury: 10, wages: 1000)).ProposedCommand).BasisPoints);
        Assert.Equal(500, Assert.IsType<SetTaxRate>(policy.Decide(Observe(600, 30, needs: 500, treasury: 10, wages: 1000)).ProposedCommand).BasisPoints);
        Assert.Null(policy.Decide(Observe(2000, 30, needs: 900, treasury: 10, wages: 1000)).ProposedCommand);
        Assert.Null(policy.Decide(Observe(1000, 30, needs: 900, treasury: 5000, wages: 1000)).ProposedCommand);
        Assert.Null(policy.Decide(Observe(1000, 30, needs: 700, treasury: 10, wages: 1000)).ProposedCommand);
        Assert.Null(policy.Decide(Observe(1000, 31, needs: 500, treasury: 10, wages: 1000)).ProposedCommand);
        AIObservation noEconomy = Observe(1000, 30, 500, 10, 1000) with { OwnEconomy = null };
        Assert.Null(policy.Decide(noEconomy).ProposedCommand);
    }

    [Fact]
    public void AdaptivePolicyRunsAreDeterministic()
    {
        Outcome first = Run(new AdaptiveTaxPolicyAI(), 360);
        Outcome second = Run(new AdaptiveTaxPolicyAI(), 360);
        Assert.Equal(first, second);
    }

    [Fact]
    public void AdaptivePolicyDoesNotChaseTreasuryIntoTheCapOverSeveralYears()
    {
        // One world is an anecdote (the world generator's staple guarantee moved the seed-42 result), so the comparison is made over eight worlds.
        long needsChasing = 0, needsAdaptive = 0, employedChasing = 0, employedAdaptive = 0;
        for (ulong seed = 1; seed <= 8; seed++)
        {
            Outcome maxTax = Run(new TaxPolicyAI(Limits.MaxTaxBasisPoints), Days, seed);
            Outcome careful = Run(new AdaptiveTaxPolicyAI(), Days, seed);
            Assert.True(maxTax.Treasury > careful.Treasury, $"seed {seed}: maximum tax does collect the biggest treasury");
            needsChasing += maxTax.Needs;
            needsAdaptive += careful.Needs;
            employedChasing += maxTax.Employed;
            employedAdaptive += careful.Employed;
        }
        Assert.True(needsChasing < needsAdaptive, $"needs {needsChasing} vs {needsAdaptive}");
        Assert.True(employedChasing < employedAdaptive, $"employment {employedChasing} vs {employedAdaptive}");

        Outcome adaptive = Run(new AdaptiveTaxPolicyAI());
        Assert.InRange(adaptive.MaxTax, 500, 2000);
        Assert.InRange(adaptive.Tax, 500, 2000);
        Assert.True(adaptive.Commands <= Days / 30, "at most one change per cooldown");
    }

    [Fact]
    public void AdaptivePolicyChangesAreMonthlyAndStepBounded()
    {
        SimHost host = NewHost();
        var ai = new AIController(host, new ControllerId(3), new CountryId(3), new AdaptiveTaxPolicyAI());
        for (int day = 0; day < 360 * 2; day++)
        {
            ai.SubmitDecision();
            host.Advance(1);
        }
        int previous = 1000;
        foreach (LoggedCommand entry in host.CommandLog.Where(e => e.Command is SetTaxRate))
        {
            var set = (SetTaxRate)entry.Command;
            Assert.Equal(0, entry.Tick % 30);
            Assert.True(Math.Abs(set.BasisPoints - previous) <= 250);
            previous = set.BasisPoints;
        }
    }

    [Fact]
    public void ReplayOfAGameWithAIIsEquivalentAndNeverInvokesTheAI()
    {
        SimHost live = NewHost();
        var policy = new CountingAdaptive();
        var ai = new AIController(live, new ControllerId(3), new CountryId(3), policy);
        for (int day = 0; day < 360 * 2; day++)
        {
            ai.SubmitDecision();
            live.Advance(1);
        }
        int callsBefore = policy.Calls;
        Assert.Contains(live.CommandLog, e => e.Command is SetTaxRate { Issuer.Value: 3 });

        string save = SaveGame.Save(live);
        Assert.Contains("tax 3 3 ", save);
        SimHost loaded = SaveGame.Load(save);

        Assert.Equal(live.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Equal(live.Tick, loaded.Tick);
        Assert.Equal(live.CommandLog, loaded.CommandLog);
        Assert.Equal(callsBefore, policy.Calls);
        Assert.Equal(save, SaveGame.Save(loaded));
    }

    private sealed class CapturePolicy : IAIDecisionPolicy
    {
        public AIObservation? Observation { get; private set; }

        public AIDecision Decide(AIObservation observation)
        {
            Observation = observation;
            return new AIDecision(observation.Controller, observation.Country, null, "capture");
        }
    }

    private sealed class CountingAdaptive : IAIDecisionPolicy
    {
        private readonly AdaptiveTaxPolicyAI _inner = new();

        public int Calls { get; private set; }

        public AIDecision Decide(AIObservation observation)
        {
            Calls++;
            return _inner.Decide(observation);
        }
    }
}
