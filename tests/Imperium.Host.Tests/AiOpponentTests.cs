using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using Imperium.Api;
using Imperium.Host;
using Imperium.Host.AI;
using Xunit.Abstractions;

namespace Imperium.Host.Tests;

public class AiOpponentTests
{
    private static readonly ControllerId P1 = new(1);
    private readonly ITestOutputHelper _out;

    public AiOpponentTests(ITestOutputHelper output) => _out = output;

    private static SimHost Player(ulong seed = 42, int countries = 4, params int[] humans)
    {
        var host = new SimHost(new NewWorldOptions(seed, countries, (humans.Length == 0 ? new[] { 1 } : humans).Select(h => new ControllerId(h)).ToImmutableArray()));
        host.SetAiConfiguration(AIConfiguration.AdaptiveTax());
        return host;
    }

    private static SimHost Spectate(ulong seed = 42) => new(new NewWorldOptions(seed, 4, ImmutableArray<ControllerId>.Empty) { Spectator = true });

    private static int Issuer(Command c) => c is ControllerCommand cc ? cc.Issuer.Value : 0;

    private static int Target(Command c) => c switch
    {
        SetTaxRate t => t.Country.Value,
        SetPublicSpending s => s.Country.Value,
        SetGovernmentPurchases p => p.Country.Value,
        _ => 0,
    };

    // ---------- defaults and controller isolation ----------

    [Fact]
    public void AiIsOffByDefaultInPlayerWorldsAndOnInSpectatorWorlds()
    {
        Assert.True(new SimHost(new NewWorldOptions(1, 3, ImmutableArray.Create(P1))).AiConfiguration.IsOff);
        Assert.Equal(AIConfiguration.AdaptiveTax(), Spectate().AiConfiguration);
    }

    [Fact]
    public void HumanCountryNeverReceivesAiCommandsAndAiCountriesDo()
    {
        SimHost host = Player();
        var ai = new AIOrchestrator(host);
        Assert.Equal(3, ai.ControllerCount);
        ai.Advance(200);
        Assert.NotEmpty(host.CommandLog);
        Assert.All(host.CommandLog, e =>
        {
            Assert.InRange(Issuer(e.Command), 2, 4);
            Assert.Equal(Issuer(e.Command), Target(e.Command));
        });
        Assert.Equal(1000, host.Server.World.Countries[0].TaxBasisPoints);
        Assert.All(host.Server.World.Countries.Skip(1), c => Assert.True(c.TaxBasisPoints < 1000));
        Assert.Equal(0, ai.Stats.Faults);
        Assert.Empty(ai.Rejections);
    }

    [Fact]
    public void SeveralHumansAreAllExcluded()
    {
        SimHost host = Player(5, 4, 1, 2);
        var ai = new AIOrchestrator(host);
        Assert.Equal(2, ai.ControllerCount);
        ai.Advance(120);
        Assert.All(host.CommandLog, e => Assert.InRange(Issuer(e.Command), 3, 4));
        Assert.Equal(1000, host.Server.World.Countries[0].TaxBasisPoints);
        Assert.Equal(1000, host.Server.World.Countries[1].TaxBasisPoints);
    }

    [Fact]
    public void ObserverIsNeverAnIssuerOrEvaluated()
    {
        SimHost host = Spectate();
        var ai = new AIOrchestrator(host);
        Assert.Equal(4, ai.ControllerCount);
        ai.Advance(150);
        int observer = host.ObserverController!.Value.Value;
        Assert.DoesNotContain(host.CommandLog, e => Issuer(e.Command) == observer);
        Assert.NotEmpty(host.CommandLog);
    }

    [Fact]
    public void EachCountryIsEvaluatedAtMostOncePerTick()
    {
        SimHost host = Player();
        var seen = new List<(long Tick, int Country)>();
        var ai = new AIOrchestrator(host, (c, country) => new Probe(host, country.Value, seen));
        ai.Advance(40);
        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.Equal(40 * 3, seen.Count);
        Assert.DoesNotContain(seen, s => s.Country == 1);
    }

    private sealed class Probe : IAIDecisionPolicy
    {
        private readonly SimHost _host;
        private readonly int _country;
        private readonly List<(long, int)> _seen;

        public Probe(SimHost host, int country, List<(long, int)> seen)
        {
            _host = host;
            _country = country;
            _seen = seen;
        }

        public AIDecision Decide(AIObservation o)
        {
            _seen.Add((_host.Tick, _country));
            return new AIDecision(o.Controller, o.Country, null, "probe");
        }
    }

    [Fact]
    public void PausedTimeMakesNoDecisionsBecauseOnlyAdvanceDecides()
    {
        SimHost host = Player();
        var seen = new List<(long, int)>();
        var ai = new AIOrchestrator(host, (c, country) => new Probe(host, country.Value, seen));
        Assert.Equal(0, ai.Stats.Passes);
        ai.Advance(3);
        Assert.Equal(3, ai.Stats.Passes);
        Assert.Equal(3, host.Tick);
        Assert.Equal(9, seen.Count);
    }

    [Fact]
    public void ChoosingAnotherCountryLeavesNoCountryUngovernedAndTheNewRulerUnevaluated()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(P1)));
        host.SetAiConfiguration(AIConfiguration.AdaptiveTax());
        PlayerSetup.ChooseCountry(host, P1, new CountryId(3));
        Assert.Equal(ControlRelation.Self, host.SnapshotFor(P1).Countries[2].Control);
        Assert.Equal(ControlRelation.Ai, host.SnapshotFor(P1).Countries[0].Control);
        Assert.All(host.Server.World.Countries, c => Assert.NotEqual(ControlRelation.Uncontrolled, c.Control));
        var ai = new AIOrchestrator(host);
        Assert.Equal(3, ai.ControllerCount);
        ai.Advance(120);
        Assert.DoesNotContain(host.CommandLog, e => e.Command is ControllerCommand && Target(e.Command) == 3);
        Assert.Contains(host.CommandLog, e => e.Command is ControllerCommand && Target(e.Command) == 1);
    }

    [Fact]
    public void ARulerWhoTakesACountryMidGameStopsBeingEvaluatedThere()
    {
        SimHost host = Player();
        var ai = new AIOrchestrator(host);
        ai.Advance(10);
        host.SubmitSystem(new RevokeControl(new ControllerId(2), new CountryId(2)));
        host.SubmitSystem(new GrantControl(P1, new CountryId(2), Permission.Sovereign));
        ai.Advance(100);
        Assert.DoesNotContain(host.CommandLog.Where(e => e.Tick > 11), e => e.Command is ControllerCommand && Target(e.Command) == 2);
    }

    // ---------- determinism ----------

    [Fact]
    public void SameSeedAndConfigurationGiveTheSameWorld()
    {
        ulong Run()
        {
            SimHost h = Player(9);
            new AIOrchestrator(h).Advance(250);
            return h.Server.World.StateHash;
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void AdvancingNTicksEqualsNSingleTicksIncludingTheDecisionSequence()
    {
        SimHost a = Player(3);
        SimHost b = Player(3);
        var oa = new AIOrchestrator(a);
        var ob = new AIOrchestrator(b);
        oa.Advance(180);
        for (int i = 0; i < 180; i++) ob.Advance(1);
        Assert.Equal(a.Server.World.StateHash, b.Server.World.StateHash);
        Assert.Equal(a.CommandLog.Select(e => (e.Tick, e.RequestId, e.Command)), b.CommandLog.Select(e => (e.Tick, e.RequestId, e.Command)));
        Assert.Equal(oa.Stats.Decisions, ob.Stats.Decisions);
    }

    private sealed class Reverse : IComparer<(int Country, int Controller)>
    {
        public int Compare((int Country, int Controller) x, (int Country, int Controller) y) => y.Country != x.Country ? y.Country.CompareTo(x.Country) : y.Controller.CompareTo(x.Controller);
    }

    [Fact]
    public void CountryIterationOrderChangesOnlyTheOrderOfRecordsNotTheWorld()
    {
        SimHost a = Player(4);
        SimHost b = Player(4);
        new AIOrchestrator(a).Advance(200);
        new AIOrchestrator(b, new Reverse()).Advance(200);
        // Order inside a tick is part of the record (request and event ids), which is why the order is fixed; commands to different countries commute, so the world itself is equal.
        Assert.NotEqual(a.Server.World.StateHash, b.Server.World.StateHash);
        Assert.True(a.Server.World.Countries.SequenceEqual(b.Server.World.Countries));
        Assert.Equal(a.SnapshotFor(P1).Economy!.Countries.Select(c => (c.Population, c.Employed, c.NeedSatisfactionPermille, c.TreasuryMilli, c.Companies)), b.SnapshotFor(P1).Economy!.Countries.Select(c => (c.Population, c.Employed, c.NeedSatisfactionPermille, c.TreasuryMilli, c.Companies)));
        Assert.Equal(a.SnapshotFor(P1).Provinces.Select(p => (p.Id, p.Population)), b.SnapshotFor(P1).Provinces.Select(p => (p.Id, p.Population)));
        static IEnumerable<(long, int, int)> Facts(SimHost h) => h.CommandLog.Select(e => (e.Tick, Issuer(e.Command), Target(e.Command))).OrderBy(x => x);
        Assert.Equal(Facts(a), Facts(b));
    }

    [Fact]
    public void ALoadedGameContinuesExactlyLikeTheUninterruptedOne()
    {
        SimHost original = Player(11);
        var oa = new AIOrchestrator(original);
        oa.Advance(130);
        original.Submit(new SetTaxRate(P1, new CountryId(1), 1700));
        oa.Advance(1);
        string save = SaveGame.Save(original);

        SimHost loaded = SaveGame.Load(save);
        Assert.Equal(original.AiConfiguration, loaded.AiConfiguration);
        Assert.Equal(original.CommandLog.Count, loaded.CommandLog.Count);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Empty(loaded.PendingCommands);

        var la = new AIOrchestrator(loaded);
        oa.Advance(200);
        la.Advance(200);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Equal(original.CommandLog.Select(e => (e.Tick, e.Command)), loaded.CommandLog.Select(e => (e.Tick, e.Command)));
    }

    [Fact]
    public void LoadingAndReplayRunNoPolicyAndInspectingHistoryRunsNoPolicy()
    {
        SimHost original = Player(2);
        new AIOrchestrator(original).Advance(150);
        string save = SaveGame.Save(original);
        var seen = new List<(long, int)>();
        SimHost loaded = SaveGame.Load(save);
        Assert.Empty(seen);
        int log = loaded.CommandLog.Count;
        var ai = new AIOrchestrator(loaded, (c, country) => new Probe(loaded, country.Value, seen));
        loaded.History.Events(P1, new HistoryFilter { Limit = int.MaxValue });
        for (long t = loaded.Tick; t >= 0; t -= 9) loaded.History.PoliticalMapAt(P1, t);
        Assert.Empty(seen);
        Assert.Equal(log, loaded.CommandLog.Count);
        Assert.Equal(0, ai.Stats.Passes);
    }

    // ---------- persistence ----------

    private static string Replace(string save, string from, string to)
    {
        Assert.Contains(from, save);
        return save.Replace(from, to, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfigurationIsSavedAndRestoredAndShapesTheFuture()
    {
        AIConfiguration custom = AIConfiguration.AdaptiveTax(min: 100, max: 3000, step: 500, cooldown: 10);
        SimHost original = Player(6);
        original.SetAiConfiguration(custom);
        var oa = new AIOrchestrator(original);
        oa.Advance(100);
        string save = SaveGame.Save(original);
        Assert.Contains("\nai adaptive-tax 1 interval=1 cooldown=10 high=800 low=650 max=3000 min=100 reserve=3 step=500\n", save);
        Assert.StartsWith("IMPERIUM-SAVE 3\n", save);
        SimHost loaded = SaveGame.Load(save);
        Assert.Equal(custom, loaded.AiConfiguration);
        Assert.Equal(100, loaded.AiConfiguration.Parameters["min"]);
        var la = new AIOrchestrator(loaded);
        oa.Advance(200);
        la.Advance(200);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.True(loaded.Server.World.Countries.Skip(1).Any(c => c.TaxBasisPoints < 500), "the custom floor of 1% must have been used");
    }

    [Fact]
    public void AnOffConfigurationRoundTripsAndKeepsAiCountriesStill()
    {
        SimHost host = new(new NewWorldOptions(1, 3, ImmutableArray.Create(P1)));
        new AIOrchestrator(host).Advance(100);
        Assert.Empty(host.CommandLog);
        SimHost loaded = SaveGame.Load(SaveGame.Save(host));
        Assert.True(loaded.AiConfiguration.IsOff);
    }

    [Theory]
    [InlineData("adaptive-tax 1", "adaptive-tax 2", "Unsupported version 2")]
    [InlineData("ai adaptive-tax", "ai mystery-policy", "Unknown AI policy 'mystery-policy'")]
    [InlineData("min=500", "min=3000", "Invalid parameters")]
    [InlineData(" step=250", "", "needs exactly the parameters")]
    [InlineData("interval=1", "interval=0", "interval")]
    [InlineData("cooldown=30", "cooldown=x", "Malformed")]
    public void AnUnsupportedOrInvalidConfigurationIsRefusedAndNothingIsSubstituted(string from, string to, string message)
    {
        SimHost host = Player(8);
        new AIOrchestrator(host).Advance(20);
        string save = Replace(SaveGame.Save(host), from, to);
        SaveException e = Assert.Throws<SaveException>(() => SaveGame.Load(save));
        Assert.Contains(message, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ASaveWithoutAnAiLineOrWithAnUnknownVersionIsRefused()
    {
        string save = SaveGame.Save(Player(8));
        string noAi = string.Join('\n', save.Split('\n').Where(l => !l.StartsWith("ai ", StringComparison.Ordinal)));
        Assert.Throws<SaveException>(() => SaveGame.Load(noAi));
        Assert.Throws<SaveException>(() => SaveGame.Load(Replace(save, "IMPERIUM-SAVE 3", "IMPERIUM-SAVE 4")));
        Assert.Throws<SaveException>(() => SaveGame.Load(Replace(save, "IMPERIUM-SAVE 3", "IMPERIUM-SAVE 1")));
    }

    private static string AsVersion2(string v3) =>
        string.Join('\n', Replace(v3, "IMPERIUM-SAVE 3", "IMPERIUM-SAVE 2").Split('\n').Where(l => !l.StartsWith("ai ", StringComparison.Ordinal)));

    [Fact]
    public void VersionTwoSavesLoadWithTheirDocumentedMeaning()
    {
        SimHost player = new(new NewWorldOptions(3, 4, ImmutableArray.Create(P1)));
        player.Advance(5);
        player.Submit(new SetTaxRate(P1, new CountryId(1), 1400));
        player.Advance(30);
        SimHost loadedPlayer = SaveGame.Load(AsVersion2(SaveGame.Save(player)));
        Assert.True(loadedPlayer.AiConfiguration.IsOff);
        Assert.Equal(player.Server.World.StateHash, loadedPlayer.Server.World.StateHash);

        SimHost spectator = Spectate(3);
        new AIOrchestrator(spectator).Advance(60);
        SimHost loadedSpectator = SaveGame.Load(AsVersion2(SaveGame.Save(spectator)));
        Assert.Equal(AIConfiguration.AdaptiveTax(), loadedSpectator.AiConfiguration);
        Assert.Equal(spectator.Server.World.StateHash, loadedSpectator.Server.World.StateHash);
    }

    [Fact]
    public void ConfigurationParsingIsCanonicalAndValidated()
    {
        AIConfiguration c = AIConfiguration.AdaptiveTax(cooldown: 15, interval: 5);
        Assert.Equal(c, AIConfiguration.Parse(c.Serialize()));
        Assert.Equal("off", AIConfiguration.Off.Serialize());
        Assert.Equal(AIConfiguration.Off, AIConfiguration.Parse("off"));
        Assert.Throws<AIConfigurationException>(() => AIConfiguration.Parse(""));
        Assert.Throws<AIConfigurationException>(() => AIConfiguration.Parse("off 1"));
        Assert.Throws<AIConfigurationException>(() => AIConfiguration.Parse("adaptive-tax 1 min=1"));
        Assert.Throws<AIConfigurationException>(() => AIConfiguration.AdaptiveTax(min: 3000, max: 1000));
        Assert.Throws<AIConfigurationException>(() => AIConfiguration.AdaptiveTax(interval: 361));
        Assert.Throws<AIConfigurationException>(() => AIConfiguration.AdaptiveTax(step: 0));
    }

    // ---------- host authorization ----------

    private sealed class Overreach : IAIDecisionPolicy
    {
        private readonly int _victim;
        private readonly int _value;

        public Overreach(int victim, int value)
        {
            _victim = victim;
            _value = value;
        }

        public AIDecision Decide(AIObservation o) => new(o.Controller, o.Country, new SetTaxRate(o.Controller, new CountryId(_victim), _value), "overreach");
    }

    [Fact]
    public void AiCommandsOutsideItsGrantsAreRefusedRecordedAndChangeNothing()
    {
        SimHost host = Player();
        ulong before = host.Server.World.StateHash;
        int cooldownTaxOfHuman = host.Server.World.Countries[0].TaxBasisPoints;
        var ai = new AIOrchestrator(host, (c, country) => c.Value == 2 ? new Overreach(1, 2500) : new Probe(host, country.Value, new()));
        ai.Advance(3);
        Assert.Empty(host.CommandLog);
        Assert.Equal(cooldownTaxOfHuman, host.Server.World.Countries[0].TaxBasisPoints);
        Assert.Equal(3, ai.Rejections.Count);
        Assert.All(ai.Rejections, r =>
        {
            Assert.Equal(Reject.NotAuthorized, r.Reason);
            Assert.Equal(2, r.Controller.Value);
            Assert.Equal(2, r.Country.Value);
            Assert.Equal("custom", r.Policy);
        });
        Assert.Equal(3, ai.Stats.Rejected);
        Assert.Equal(0, ai.Stats.Accepted);
        Assert.NotEqual(before, host.Server.World.StateHash);
    }

    [Fact]
    public void AnOutOfRangeAiCommandIsRefusedByValidation()
    {
        SimHost host = Player();
        var ai = new AIOrchestrator(host, (c, country) => c.Value == 3 ? new Overreach(3, 9000) : new Probe(host, country.Value, new()));
        ai.Advance(2);
        Assert.All(ai.Rejections, r => Assert.Equal(Reject.OutOfRange, r.Reason));
        Assert.Equal(1000, host.Server.World.Countries[2].TaxBasisPoints);
        Assert.Empty(host.CommandLog);
    }

    private sealed class Impostor : IAIDecisionPolicy
    {
        public AIDecision Decide(AIObservation o) => new(o.Controller, o.Country, new SetTaxRate(new ControllerId(1), o.Country, 100), "impostor");
    }

    [Fact]
    public void APolicyThatSpeaksForAnotherControllerIsAFaultAndSendsNothing()
    {
        SimHost host = Player();
        var ai = new AIOrchestrator(host, (c, country) => new Impostor());
        ai.Advance(2);
        Assert.Equal(6, ai.Faults.Count);
        Assert.All(ai.Faults, f =>
        {
            Assert.Equal("custom", f.Policy);
            Assert.Contains("different controller", f.Message);
            Assert.NotEqual(1, f.Country.Value);
        });
        Assert.Empty(host.CommandLog);
        Assert.Equal(2, host.Tick);
    }

    [Fact]
    public void HumanAndAiCommandsKeepTheirOwnIssuersInOneLog()
    {
        SimHost host = Player(12);
        var ai = new AIOrchestrator(host);
        host.Submit(new SetTaxRate(P1, new CountryId(1), 2222));
        ai.Advance(1);
        ai.Advance(60);
        Assert.Contains(host.CommandLog, e => Issuer(e.Command) == 1 && Target(e.Command) == 1);
        Assert.Contains(host.CommandLog, e => Issuer(e.Command) is >= 2 and <= 4);
        Assert.True(host.CommandLog.Select(e => e.RequestId).SequenceEqual(host.CommandLog.Select(e => e.RequestId).OrderBy(x => x)));
    }

    // ---------- performance ----------

    [Fact]
    public void CostOfAiInPlayerAndSpectatorWorlds()
    {
        double Time(SimHost h, bool ai)
        {
            var o = new AIOrchestrator(h);
            var sw = Stopwatch.StartNew();
            if (ai) o.Advance(720);
            else h.Advance(720);
            return sw.Elapsed.TotalMilliseconds;
        }
        Time(Player(1), true);
        double playerOff = Time(new SimHost(new NewWorldOptions(1, 4, ImmutableArray.Create(P1))), false);
        double playerOn = Time(Player(1), true);
        double specOn = Time(Spectate(1), true);
        double specOff = Time(Spectate(1), false);
        long alloc0 = GC.GetAllocatedBytesForCurrentThread();
        Time(Player(2), true);
        long allocOn = GC.GetAllocatedBytesForCurrentThread() - alloc0;
        alloc0 = GC.GetAllocatedBytesForCurrentThread();
        Time(new SimHost(new NewWorldOptions(2, 4, ImmutableArray.Create(P1))), false);
        long allocOff = GC.GetAllocatedBytesForCurrentThread() - alloc0;
        _out.WriteLine($"720 ticks, 4 countries: player 1 human+3 AI {playerOn:F0} ms vs AI off {playerOff:F0} ms; spectator 4 AI {specOn:F0} ms vs raw advance {specOff:F0} ms; allocations with AI {allocOn / 1048576.0:F0} MiB vs without {allocOff / 1048576.0:F0} MiB");
    }
}
