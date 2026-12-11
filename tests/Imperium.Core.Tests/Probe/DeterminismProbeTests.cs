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

    [Fact]
    public void MoneyIsConserved_AgainstIndependentlyComputedInitialTotal()
    {
        foreach (ulong seed in Seeds)
        {
            var scenario = new Scenario(seed);
            Imperium.Core.Numerics.Money initial = scenario.InitialMoney;
            for (int t = 0; t < 1500; t++) scenario.Step(t);
            Assert.Equal(initial, scenario.Stats.TotalMoney);
        }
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
