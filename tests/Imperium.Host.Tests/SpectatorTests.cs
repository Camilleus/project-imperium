using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using Imperium.Api;
using Imperium.Host;
using Imperium.Host.AI;
using Xunit.Abstractions;

namespace Imperium.Host.Tests;

public class SpectatorTests
{
    private readonly ITestOutputHelper _out;

    public SpectatorTests(ITestOutputHelper output) => _out = output;

    private static SimHost Spectate(ulong seed = 42, int countries = 4) =>
        new(new NewWorldOptions(seed, countries, ImmutableArray<ControllerId>.Empty) { Spectator = true });

    [Fact]
    public void SpectatorSessionHasAnObserverAndNoHumanAndNoControlledCountry()
    {
        SimHost host = Spectate();
        ControllerId observer = host.ObserverController!.Value;
        Assert.DoesNotContain(host.Server.Controllers, c => c.Kind == ControllerKind.Human);
        Assert.Single(host.Server.Controllers, c => c.Kind == ControllerKind.Observer);
        Assert.Equal(4, host.Server.Controllers.Count(c => c.Kind == ControllerKind.Ai));
        Assert.DoesNotContain(host.Server.Grants, g => g.Controller == observer);
        WorldSnapshot view = host.SnapshotFor(observer);
        Assert.DoesNotContain(view.Countries, c => c.Control == ControlRelation.Self);
        Assert.All(view.Countries, c => Assert.Equal(ControlRelation.Ai, c.Control));
        Assert.Equal(4, view.Economy!.Countries.Length);
    }

    [Fact]
    public void PlayerSessionHasNoObserver()
    {
        var host = new SimHost(new NewWorldOptions(1, 3, ImmutableArray.Create(new ControllerId(1))));
        Assert.Null(host.ObserverController);
    }

    [Fact]
    public void ObserverCommandsAreRefusedByAuthorizationAndChangeNothing()
    {
        SimHost host = Spectate();
        ControllerId o = host.ObserverController!.Value;
        ulong hash = host.Server.World.StateHash;
        long a = host.Submit(new SetTaxRate(o, new CountryId(1), 3000));
        long b = host.Submit(new SetPublicSpending(o, new CountryId(2), 100));
        long c = host.Submit(new SetGovernmentPurchases(o, new CountryId(3), 100, 1));
        Assert.Empty(host.PendingCommands);
        Assert.All(host.DrainResults().Where(r => r.RequestId is var id && (id == a || id == b || id == c)), r => Assert.Equal(Reject.NotAuthorized, r.Reason));
        host.SubmitSystem(new GrantControl(o, new CountryId(1), Permission.Sovereign));
        host.Advance(1);
        Assert.DoesNotContain(host.Server.Grants, g => g.Controller == o);
        Assert.DoesNotContain(host.CommandLog, e => e.Command is GrantControl);
        Assert.Equal(1000, host.Server.World.Countries[0].TaxBasisPoints);
        Assert.NotEqual(hash, host.Server.World.StateHash);
    }

    [Fact]
    public void ObserverIsNotAnAiAndCannotBeCommandedAsOne()
    {
        SimHost host = Spectate();
        var orchestrator = AIOrchestrator.WithAdaptiveTax(host);
        Assert.Equal(4, orchestrator.ControllerCount);
    }

    [Fact]
    public void SpectatorWorldRunsOnItsOwnThroughTheExistingAi()
    {
        SimHost host = Spectate();
        var ai = AIOrchestrator.WithAdaptiveTax(host);
        ai.Advance(360);
        OrchestrationStats s = ai.Stats;
        Assert.Equal(360, host.Tick);
        Assert.Equal(360, s.Passes);
        Assert.Equal(360 * 4, s.Decisions);
        Assert.Equal(0, s.Faults);
        Assert.Equal(s.Submitted, s.Accepted + s.Rejected);
        Assert.Equal(s.Decisions, s.Holds + s.Submitted);
        Assert.Equal(s.Submitted, host.CommandLog.Count);
    }

    [Fact]
    public void SplittingTheTicksDifferentlyGivesTheSameWorld()
    {
        SimHost a = Spectate(7);
        SimHost b = Spectate(7);
        var oa = AIOrchestrator.WithAdaptiveTax(a);
        var ob = AIOrchestrator.WithAdaptiveTax(b);
        oa.Advance(200);
        foreach (int chunk in new[] { 1, 7, 30, 2, 60, 100 }) ob.Advance(chunk);
        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.Server.World.StateHash, b.Server.World.StateHash);
        Assert.Equal(a.CommandLog.Select(e => (e.Tick, e.Command)), b.CommandLog.Select(e => (e.Tick, e.Command)));
    }

    [Fact]
    public void DecisionsAreVisitedInStableControllerOrder()
    {
        SimHost host = Spectate();
        var seen = new System.Collections.Generic.List<int>();
        var ai = new AIOrchestrator(host, (c, _) => new Recording(c.Value, seen));
        ai.Decide();
        Assert.Equal(new[] { 1, 2, 3, 4 }, seen);
    }

    private sealed class Recording : IAIDecisionPolicy
    {
        private readonly int _id;
        private readonly System.Collections.Generic.List<int> _seen;

        public Recording(int id, System.Collections.Generic.List<int> seen)
        {
            _id = id;
            _seen = seen;
        }

        public AIDecision Decide(AIObservation o)
        {
            _seen.Add(_id);
            return new AIDecision(o.Controller, o.Country, null, "recorded");
        }
    }

    private sealed class Faulty : IAIDecisionPolicy
    {
        public AIDecision Decide(AIObservation o) => throw new InvalidOperationException("boom");
    }

    private sealed class Counting : IAIDecisionPolicy
    {
        private readonly IAIDecisionPolicy _inner = new AdaptiveTaxPolicyAI();
        public int Calls;

        public AIDecision Decide(AIObservation o)
        {
            Calls++;
            return _inner.Decide(o);
        }
    }

    [Fact]
    public void AFaultyPolicyIsReportedAndTheWorldKeepsRunning()
    {
        SimHost host = Spectate();
        var ai = new AIOrchestrator(host, (c, _) => c.Value == 2 ? new Faulty() : new AdaptiveTaxPolicyAI());
        ai.Advance(35);
        Assert.Equal(35, host.Tick);
        Assert.Equal(35, ai.Stats.Faults);
        Assert.All(ai.Faults, f => Assert.Equal(2, f.Controller.Value));
        Assert.Equal(35 * 3, ai.Stats.Decisions);
    }

    [Fact]
    public void AnAiThatHasNothingToDoLeavesNoCommandsAndNoError()
    {
        SimHost host = Spectate();
        var ai = new AIOrchestrator(host, (c, _) => new Recording(c.Value, new()));
        ai.Advance(90);
        Assert.Equal(90, host.Tick);
        Assert.Empty(host.CommandLog);
        Assert.Equal(0, ai.Stats.Faults);
        Assert.Equal(90 * 4, ai.Stats.Holds);
    }

    [Fact]
    public void LoadingReplaysTheLogAndNeverCallsAPolicyThenContinuesIdentically()
    {
        SimHost original = Spectate(11);
        AIOrchestrator.WithAdaptiveTax(original).Advance(200);
        Assert.NotEmpty(original.CommandLog);
        string save = SaveGame.Save(original);
        SimHost loaded = SaveGame.Load(save);
        Assert.NotNull(loaded.ObserverController);
        Assert.Equal(original.Options.Spectator, loaded.Options.Spectator);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Equal(original.CommandLog.Count, loaded.CommandLog.Count);

        Counting probe = null!;
        var ai = new AIOrchestrator(loaded, (c, _) => c.Value == 1 ? probe = new Counting() : new AdaptiveTaxPolicyAI());
        Assert.Equal(0, probe.Calls);
        ai.Advance(100);
        AIOrchestrator.WithAdaptiveTax(original).Advance(100);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Equal(100, probe.Calls);
    }

    [Fact]
    public void ObserverReadsHistoryInFullAndBrowsingDoesNotChangeTheWorld()
    {
        SimHost host = Spectate(5);
        AIOrchestrator.WithAdaptiveTax(host).Advance(400);
        ControllerId o = host.ObserverController!.Value;
        HistoryPage all = host.History.Events(o, new HistoryFilter { Limit = int.MaxValue });
        Assert.Contains(all.Events, e => e.Kind == HistoryEventKind.TaxRateChanged);
        Assert.Equal(4, all.Events.Count(e => e.Kind == HistoryEventKind.CountryFounded));
        Assert.Equal(host.CommandLog.Count + 4, all.Total);
        ulong hash = host.Server.World.StateHash;
        int log = host.CommandLog.Count;
        for (long t = host.Tick; t >= 0; t -= 13) host.History.PoliticalMapAt(o, t);
        host.History.Buckets(o, new HistoryFilter { Limit = int.MaxValue }, 30);
        Assert.Equal(hash, host.Server.World.StateHash);
        Assert.Equal(log, host.CommandLog.Count);
        Assert.Equal(host.Tick, host.History.Horizon);
        Assert.Equal(host.SnapshotFor(o).StateHash, hash);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void AutonomousWorldsAreReproducibleAcrossRuns(ulong seed)
    {
        ulong Run()
        {
            SimHost h = Spectate(seed);
            AIOrchestrator.WithAdaptiveTax(h).Advance(360);
            return h.Server.World.StateHash;
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void SpectatorOptionsRejectHumanPlayers()
    {
        Assert.Throws<ArgumentException>(() => new SimHost(new NewWorldOptions(1, 3, ImmutableArray.Create(new ControllerId(1))) { Spectator = true }));
    }

    [Fact]
    public void PerTickDecisionCostIsMeasured()
    {
        SimHost host = Spectate(42, 8);
        var ai = AIOrchestrator.WithAdaptiveTax(host);
        var sw = Stopwatch.StartNew();
        ai.Advance(360);
        double withAi = sw.Elapsed.TotalMilliseconds;
        SimHost bare = Spectate(42, 8);
        sw.Restart();
        bare.Advance(360);
        double without = sw.Elapsed.TotalMilliseconds;
        _out.WriteLine($"8 countries, 360 ticks: with AI every tick {withAi:F0} ms, plain advance {without:F0} ms");
    }
}
