using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Imperium.DeterminismProbe;


namespace Imperium.Core.Tests.Probe;

public class DeterminismProbeTests
{
    private static readonly ulong[] Seeds = { 1, 2, 3, 42, 20260101 };

    [Fact]
    public void SameSeed_ProducesIdenticalTickHashes()
    {
        ProbeResult a = ProbeRunner.Run(7, 720);
        ProbeResult b = ProbeRunner.Run(7, 720);
        Assert.Equal(a.TickHashes, b.TickHashes);
        Assert.Equal(a.FinalHash, b.FinalHash);
        Assert.Equal(a.Stats, b.Stats);
    }

    [Fact]
    public void DifferentSeeds_Diverge()
    {
        ProbeResult[] results = Seeds.Select(s => ProbeRunner.Run(s, 360)).ToArray();
        Assert.Equal(Seeds.Length, results.Select(r => r.FinalHash).Distinct().Count());
        Assert.Equal(Seeds.Length, results.Select(r => r.TickHashes[0]).Distinct().Count());
    }

    [Fact]
    public void ShorterRun_IsPrefixOfLongerRun()
    {
        ProbeResult shortRun = ProbeRunner.Run(3, 200);
        ProbeResult longRun = ProbeRunner.Run(3, 800);
        Assert.Equal(shortRun.TickHashes, longRun.TickHashes.Take(200).ToArray());
    }

    [Fact]
    public void EveryTickProducesADistinctHash()
    {
        ProbeResult r = ProbeRunner.Run(1, 1800);
        Assert.Equal(r.TickHashes.Length, r.TickHashes.Distinct().Count());
    }

    [Fact]
    public void Invariants_HoldForTenSimulatedYears_OnAllDefaultSeeds()
    {
        foreach (ulong seed in Seeds)
        {
            ProbeResult r = ProbeRunner.Run(seed, 3600);
            Assert.Null(r.InvariantViolation);
        }
    }

    /// <summary>Regenerates the setup stream with its own code (draw order: population, treasury, grain, fertility; then home, cash).</summary>
    [Fact]
    public void InitialState_MatchesAnIndependentRegenerationOfTheSetupStream()
    {
        foreach (ulong seed in Seeds)
        {
            Imperium.Core.Random.Rng setup = Imperium.Core.Random.Rng.Derive(seed, 0, 0, 0);
            long population = 0, grainUnits = 0, moneyUnits = 0;
            for (int i = 0; i < Scenario.InitialSettlements; i++)
            {
                population += 800 + setup.NextInt(4200);
                moneyUnits += 500 + setup.NextInt(1500);
                grainUnits += 200 + setup.NextInt(800);
                setup.NextInt(100);
            }
            for (int i = 0; i < Scenario.InitialMerchants; i++)
            {
                setup.NextInt(Scenario.InitialSettlements);
                moneyUnits += 100 + setup.NextInt(400);
            }

            var scenario = new Scenario(seed);
            ScenarioSnapshot snapshot = scenario.Snapshot(0);
            Assert.Equal(moneyUnits * 1000, scenario.InitialMoney.Milli);
            Assert.Equal(population, snapshot.Settlements.Sum(p => p.Value.Population));
            Assert.Equal(grainUnits * 1000, snapshot.Settlements.Sum(p => p.Value.Grain.Milli));
            Assert.Equal(Scenario.InitialSettlements, snapshot.Settlements.Count);
            Assert.Equal(Scenario.InitialMerchants, snapshot.Merchants.Count);
        }
    }

    [Fact]
    public void MoneyIsConserved_AgainstTheIndependentlyRegeneratedInitialTotal()
    {
        foreach (ulong seed in Seeds)
        {
            var scenario = new Scenario(seed);
            Imperium.Core.Numerics.Money initial = scenario.InitialMoney;
            for (int t = 0; t < 1500; t++) scenario.Step(t);
            Assert.Equal(initial, scenario.Stats.TotalMoney);
        }
    }

    [Fact]
    public void LongHorizon_TwoHundredYears_KeepsAllLedgersBalanced_AndTheWorldBounded()
    {
        foreach (ulong seed in new ulong[] { 1, 42 })
        {
            var scenario = new Scenario(seed);
            int maxSettlements = 0;
            for (int t = 0; t < 72_000; t++)
            {
                scenario.Step(t);
                if (t % 360 == 359)
                {
                    Assert.Null(scenario.CheckInvariants());
                    maxSettlements = Math.Max(maxSettlements, scenario.Stats.Settlements);
                }
            }
            Assert.InRange(maxSettlements, 1, Scenario.MaxSettlements);
            Assert.InRange(scenario.Stats.Population, 1, 2_000_000);
        }
    }

    [Fact]
    public void Hash_ChangesWhenAnyHashedElementOfTheStateChanges()
    {
        var scenario = new Scenario(3);
        for (int t = 0; t < 400; t++) scenario.Step(t);
        ScenarioSnapshot baseline = scenario.Snapshot(399);
        ulong reference = ScenarioDigest.Compute(baseline);
        Assert.Equal(scenario.Hash(399), reference);

        var perturbed = new System.Collections.Generic.Dictionary<string, ScenarioSnapshot>();
        ScenarioHeader h = baseline.Header;
        perturbed["tick"] = baseline with { Header = h with { Tick = h.Tick + 1 } };
        perturbed["weather"] = baseline with { Header = h with { Weather = new Imperium.Core.Numerics.Fixed(h.Weather.Raw + 1) } };
        perturbed["crown"] = baseline with { Header = h with { Crown = new Imperium.Core.Numerics.Money(h.Crown.Milli + 1) } };
        perturbed["famines"] = baseline with { Header = h with { Famines = h.Famines + 1 } };
        perturbed["revolts"] = baseline with { Header = h with { Revolts = h.Revolts + 1 } };
        perturbed["chronicle"] = baseline with { Header = h with { Chronicle = h.Chronicle + 1 } };
        perturbed["trades"] = baseline with { Header = h with { Trades = h.Trades + 1 } };
        perturbed["foundings"] = baseline with { Header = h with { Foundings = h.Foundings + 1 } };
        perturbed["abandonments"] = baseline with { Header = h with { Abandonments = h.Abandonments + 1 } };
        perturbed["settlement last id"] = baseline with { Header = h with { SettlementLastId = h.SettlementLastId + 1 } };
        perturbed["merchant last id"] = baseline with { Header = h with { MerchantLastId = h.MerchantLastId + 1 } };

        foreach (int index in new[] { 0, baseline.Settlements.Count - 1 })
        {
            var original = baseline.Settlements[index];
            void Variant(string name, Func<Settlement, Settlement> change)
            {
                var list = baseline.Settlements.ToList();
                list[index] = new(original.Key, change(original.Value));
                perturbed[$"settlement[{index}].{name}"] = baseline with { Settlements = list };
            }
            Variant("population", s => { s.Population++; return s; });
            Variant("treasury", s => { s.Treasury = new Imperium.Core.Numerics.Money(s.Treasury.Milli + 1); return s; });
            Variant("grain", s => { s.Grain = new Imperium.Core.Numerics.Quantity(s.Grain.Milli + 1); return s; });
            Variant("fertility", s => { s.Fertility = new Imperium.Core.Numerics.Fixed(s.Fertility.Raw + 1); return s; });
            Variant("unrest", s => { s.Unrest = new Imperium.Core.Numerics.Fixed(s.Unrest.Raw + 1); return s; });
            Variant("radius", s => { s.Radius = new Imperium.Core.Numerics.Fixed(s.Radius.Raw + 1); return s; });
            Variant("region", s => { s.Region = (s.Region + 1) % Scenario.RegionCount; return s; });
            var relabelled = baseline.Settlements.ToList();
            relabelled[index] = new(new Imperium.Core.Entities.Id<SettlementKind>(original.Key.Value + 1000), original.Value);
            perturbed[$"settlement[{index}].id"] = baseline with { Settlements = relabelled };
        }

        foreach (int index in new[] { 0, baseline.Merchants.Count - 1 })
        {
            var original = baseline.Merchants[index];
            void Variant(string name, Func<Merchant, Merchant> change)
            {
                var list = baseline.Merchants.ToList();
                list[index] = new(original.Key, change(original.Value));
                perturbed[$"merchant[{index}].{name}"] = baseline with { Merchants = list };
            }
            Variant("home", m => { m.Home = new Imperium.Core.Entities.Id<SettlementKind>(m.Home.Value + 1); return m; });
            Variant("cash", m => { m.Cash = new Imperium.Core.Numerics.Money(m.Cash.Milli + 1); return m; });
            Variant("stock", m => { m.Stock = new Imperium.Core.Numerics.Quantity(m.Stock.Milli + 1); return m; });
        }

        perturbed["settlement removed"] = baseline with { Settlements = baseline.Settlements.Skip(1).ToList() };
        perturbed["settlement duplicated"] = baseline with { Settlements = baseline.Settlements.Concat(baseline.Settlements.Take(1)).ToList() };
        perturbed["settlements swapped"] = baseline with { Settlements = baseline.Settlements.Skip(1).Take(1).Concat(baseline.Settlements.Take(1)).Concat(baseline.Settlements.Skip(2)).ToList() };
        perturbed["merchant removed"] = baseline with { Merchants = baseline.Merchants.Skip(1).ToList() };

        foreach ((string name, ScenarioSnapshot snapshot) in perturbed)
        {
            Assert.True(ScenarioDigest.Compute(snapshot) != reference, $"hash ignores: {name}");
        }
        Assert.Equal(perturbed.Count, perturbed.Values.Select(ScenarioDigest.Compute).Distinct().Count());
    }

    [Fact]
    public void Hash_DependsOnTheTickArgument()
    {
        var scenario = new Scenario(1);
        scenario.Step(0);
        Assert.NotEqual(scenario.Hash(0), scenario.Hash(1));
    }

    /// <summary>Guards the scenario against silently losing coverage of a Core primitive or branch.</summary>
    [Fact]
    public void DefaultSeeds_ExerciseEveryScenarioBranch()
    {
        ScenarioStats[] stats = Seeds.Select(s => ProbeRunner.Run(s, 3600).Stats).ToArray();
        Assert.True(stats.Sum(s => s.Famines) > 0, "famine events");
        Assert.True(stats.Sum(s => s.Revolts) > 0, "revolt cascade");
        Assert.True(stats.Sum(s => s.Foundings) > 0, "table additions");
        Assert.True(stats.Sum(s => s.Abandonments) > 0, "table tombstones");
        Assert.True(stats.Sum(s => s.Trades) > 0, "trade with money/quantity transfer");
        Assert.True(stats.Sum(s => s.ChronicleEntries) > 0, "chronicle events from handlers");
        Assert.All(stats, s => Assert.True(s.Settlements > Scenario.InitialSettlements / 2));
    }

    [Fact]
    public async Task ConcurrentRuns_GiveTheSameResultAsSequentialRuns()
    {
        ProbeResult[] sequential = Seeds.Select(s => ProbeRunner.Run(s, 720)).ToArray();
        ProbeResult[] parallel = await Task.WhenAll(Seeds.Select(s => Task.Run(() => ProbeRunner.Run(s, 720))));
        for (int i = 0; i < Seeds.Length; i++)
        {
            Assert.Equal(sequential[i].TickHashes, parallel[i].TickHashes);
        }
    }

    [Fact]
    public void Write_ProducesStableLineFormat()
    {
        ProbeResult r = ProbeRunner.Run(5, 3);
        var writer = new StringWriter { NewLine = "\n" };
        ProbeRunner.Write(writer, r);
        string[] lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("seed=5 ticks=3", lines[0]);
        for (int t = 0; t < 3; t++) Assert.Equal($"seed=5 tick={t} hash={r.TickHashes[t]:x16}", lines[1 + t]);
        Assert.Equal($"seed=5 final={r.FinalHash:x16}", lines[4]);
        Assert.StartsWith("seed=5 stats settlements=", lines[5]);
        Assert.Equal("seed=5 invariants=ok", lines[6]);
        Assert.DoesNotContain('\r', writer.ToString());
    }

    [Fact]
    public void Program_WritesOutputFile_AndReturnsZero()
    {
        string path = Path.Combine(Path.GetTempPath(), $"imperium-probe-{Guid.NewGuid():N}.txt");
        try
        {
            Assert.Equal(0, Program.Main(new[] { "--seeds", "1,2", "--ticks", "50", "--out", path }));
            string[] lines = File.ReadAllLines(path);
            Assert.StartsWith("# imperium-determinism-probe format=1 ticks=50 seeds=2", lines[0]);
            Assert.Equal(2, lines.Count(l => l.EndsWith("repeatable=yes", StringComparison.Ordinal)));
            Assert.Equal(100, lines.Count(l => l.Contains(" tick=", StringComparison.Ordinal)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("--ticks")]
    [InlineData("--ticks", "0")]
    [InlineData("--ticks", "abc")]
    [InlineData("--seeds", "")]
    [InlineData("--seeds", "-1")]
    public void Program_RejectsInvalidArguments_WithExitCode1(params string[] args)
    {
        Assert.Equal(1, Program.Main(args));
    }
}
