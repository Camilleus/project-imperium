using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using Imperium.Sim.History;
using Xunit.Abstractions;

namespace Imperium.Sim.Tests;

/// <summary>Measurements of the history register and the territorial timeline at a scale far beyond M1 (a 500-year game, 2000 provinces, one million events). Bounds are deliberately loose; the numbers go into the TEON-0159 report.</summary>
public class HistoryBenchmarkTests
{
    private const int Provinces = 2000;
    private const int Years = 500;
    private const int Events = 1_000_000;
    private readonly ITestOutputHelper _out;

    public HistoryBenchmarkTests(ITestOutputHelper output) => _out = output;

    private static HistoryArchive Build(int events, long ticks, int provinces)
    {
        var rng = new System.Random(2024);
        var archive = new HistoryArchive();
        for (int i = 0; i < events; i++)
        {
            long tick = (long)((double)i / events * ticks);
            var type = i % 5 == 0 ? HistoryEventType.TaxRateChanged : (HistoryEventType)(200 + rng.Next(0, 4));
            if (type == HistoryEventType.TaxRateChanged)
            {
                archive.Append(tick, type, 1 + rng.Next(0, 40), data: ImmutableArray.Create(new HistoryField("old", rng.Next(0, 4000)), new HistoryField("new", rng.Next(0, 4000))));
            }
            else
            {
                archive.Append(tick, type, 1 + rng.Next(0, 40), secondary: ImmutableArray.Create(1 + rng.Next(0, 40)), provinces: ImmutableArray.Create(1 + rng.Next(0, provinces)));
            }
        }
        return archive;
    }

    [Fact]
    public void LargeRegisterAndTimelineStayFastAndSmall()
    {
        const long ticks = Years * 360L;
        long memBefore = GC.GetTotalMemory(true);
        var sw = Stopwatch.StartNew();
        HistoryArchive archive = Build(Events, ticks, Provinces);
        double build = sw.Elapsed.TotalMilliseconds;
        long memAfter = GC.GetTotalMemory(true);
        _out.WriteLine($"register: {Events:N0} events built in {build:F0} ms; ~{(memAfter - memBefore) / (double)Events:F0} bytes/event ({(memAfter - memBefore) / 1048576.0:F1} MiB)");

        var owners = Enumerable.Range(0, Provinces).Select(i => 1 + i % 40).ToImmutableArray();
        foreach (int interval in new[] { 64, 256, 1024, 4096, int.MaxValue })
        {
            var timeline = new TerritorialTimeline(owners, interval);
            sw.Restart();
            timeline.Sync(archive);
            double sync = sw.Elapsed.TotalMilliseconds;
            long cpBytes = (long)timeline.CheckpointCount * Provinces * 12;
            var rng = new System.Random(1);
            const int lookups = 400;
            sw.Restart();
            long sink = 0;
            for (int i = 0; i < lookups; i++) sink += timeline.StateAt(rng.NextInt64(0, ticks))[7].Owner;
            double lookup = sw.Elapsed.TotalMilliseconds / lookups;
            sw.Restart();
            for (int i = 0; i < 400; i++) sink += timeline.StateAt(ticks / 2 + i)[7].Owner;
            double scrub = sw.Elapsed.TotalMilliseconds / 400;
            _out.WriteLine($"timeline interval={(interval == int.MaxValue ? "none" : interval.ToString())}: territorial events={timeline.TerritorialEventCount:N0}, checkpoints={timeline.CheckpointCount:N0} ({cpBytes / 1048576.0:F1} MiB), sync {sync:F0} ms, random StateAt {lookup:F3} ms, adjacent-tick scrub {scrub:F3} ms (sink {sink})");
            if (interval == TerritorialTimeline.DefaultCheckpointInterval) Assert.True(lookup < 5, $"random lookup {lookup} ms");
        }

        sw.Restart();
        ImmutableArray<HistoryEvent> country = archive.Query(new HistoryQuery { CountryId = 7, FromTick = ticks / 2, ToTick = ticks / 2 + 360 * 5, Limit = 200 });
        double q1 = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        ImmutableArray<HistoryEvent> province = archive.Query(new HistoryQuery { ProvinceId = 1234, Limit = 200 });
        double q2 = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        ImmutableArray<HistoryEvent> world = archive.Query(new HistoryQuery { FromTick = ticks / 2, ToTick = ticks / 2 + 360, Categories = HistoryCategory.Territory, MinImportance = HistoryImportance.Notable, Limit = 200 });
        double q3 = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        int total = archive.CountMatching(new HistoryQuery { CountryId = 7 });
        double q4 = sw.Elapsed.TotalMilliseconds;
        _out.WriteLine($"queries over {Events:N0} events: country+5y window {q1:F2} ms ({country.Length}), province {q2:F2} ms ({province.Length}), world 1y territory notable+ {q3:F2} ms ({world.Length}), count of one country's events {q4:F1} ms ({total:N0})");
        Assert.True(q1 < 50 && q2 < 50 && q3 < 200);
    }

    [Fact]
    public void RegisterGrowthIsLinearAndCheckpointsAreProportionalToEventsNotTicks()
    {
        var owners = Enumerable.Range(0, 300).Select(i => 1 + i % 8).ToImmutableArray();
        foreach (int events in new[] { 10_000, 100_000 })
        {
            HistoryArchive archive = Build(events, 360L * 100, 300);
            var timeline = new TerritorialTimeline(owners, 256);
            timeline.Sync(archive);
            _out.WriteLine($"{events:N0} events -> {timeline.TerritorialEventCount:N0} territorial, {timeline.CheckpointCount} checkpoints");
            Assert.Equal(timeline.TerritorialEventCount / 256, timeline.CheckpointCount);
        }
    }
}
