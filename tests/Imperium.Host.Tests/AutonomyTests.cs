using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using Imperium.Api;
using Imperium.Host;
using Imperium.Host.AI;
using Xunit.Abstractions;

namespace Imperium.Host.Tests;

/// <summary>
/// Long unattended runs of spectator worlds. They measure; they do not tune. A country that stagnates or shrinks is a finding, not a failure.
/// The short sweep runs with the suite; set IMPERIUM_LONG=1 for 10, 20 and 50 years.
/// </summary>
public class AutonomyTests
{
    private const int Year = 360;
    private readonly ITestOutputHelper _out;

    public AutonomyTests(ITestOutputHelper output) => _out = output;

    private sealed record Reading(long Population, long Employed, long Workforce, long Needs, long Treasury, int Troubled);

    private static Reading Read(SimHost host)
    {
        WorldSnapshot w = host.SnapshotFor(host.ObserverController!.Value);
        long pop = 0, emp = 0, work = 0, needs = 0, treasury = 0;
        int troubled = 0;
        foreach (CountryEconomyView c in w.Economy!.Countries)
        {
            pop += c.Population;
            emp += c.Employed;
            work += c.Workforce;
            needs += c.NeedSatisfactionPermille * c.Population;
            treasury += w.Countries[c.Country.Value - 1].TreasuryMilli;
            if (c.NeedSatisfactionPermille < 500 || w.Countries[c.Country.Value - 1].TreasuryMilli <= 0) troubled++;
        }
        return new Reading(pop, emp, work, pop == 0 ? 0 : needs / pop, treasury, troubled);
    }

    private (ulong Hash, OrchestrationStats Stats, int Commands, double Ms) Run(ulong seed, int years)
    {
        var host = new SimHost(new NewWorldOptions(seed, 4, ImmutableArray<ControllerId>.Empty) { Spectator = true });
        AIOrchestrator ai = AIOrchestrator.WithAdaptiveTax(host);
        Reading start = Read(host);
        var sw = Stopwatch.StartNew();
        ai.Advance(years * Year);
        double ms = sw.Elapsed.TotalMilliseconds;
        Reading end = Read(host);
        OrchestrationStats s = ai.Stats;
        long mean = host.Server.World.Countries.Sum(c => c.TaxBasisPoints) / 4;
        _out.WriteLine($"seed {seed} {years,2}y: {ms,7:F0} ms | decisions {s.Decisions,6}, commands {s.Submitted,3} (acc {s.Accepted}, rej {s.Rejected}), faults {s.Faults} | pop {start.Population}->{end.Population} ({(end.Population - start.Population) * 100.0 / Math.Max(1, start.Population):+0.0;-0.0}%) | employed {(start.Workforce == 0 ? 0 : start.Employed * 1000 / start.Workforce) / 10.0:F1}%->{(end.Workforce == 0 ? 0 : end.Employed * 1000 / end.Workforce) / 10.0:F1}% | needs {start.Needs / 10.0:F1}%->{end.Needs / 10.0:F1}% | treasury {start.Treasury / 1000}->{end.Treasury / 1000} | mean tax {mean / 100.0:F1}% | troubled countries {start.Troubled}->{end.Troubled} of 4");
        Assert.Equal(years * Year, host.Tick);
        Assert.Equal(0, s.Faults);
        Assert.True(end.Population >= 0);
        return (host.Server.World.StateHash, s, host.CommandLog.Count, ms);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void OneAndTwoYearsRunUnattendedWithoutFaults(ulong seed)
    {
        Run(seed, 1);
        Run(seed, 2);
    }

    [Fact]
    public void ALongRunIsReproducible()
    {
        Assert.Equal(Run(4, 3).Hash, Run(4, 3).Hash);
    }

    [Fact]
    public void LongHorizons()
    {
        if (Environment.GetEnvironmentVariable("IMPERIUM_LONG") != "1")
        {
            _out.WriteLine("skipped: set IMPERIUM_LONG=1");
            return;
        }
        foreach (ulong seed in new[] { 1UL, 2UL, 3UL })
        {
            foreach (int years in new[] { 10, 20, 50 }) Run(seed, years);
        }
        var a = Run(1, 10);
        Assert.Equal(a.Hash, Run(1, 10).Hash);
    }
}
