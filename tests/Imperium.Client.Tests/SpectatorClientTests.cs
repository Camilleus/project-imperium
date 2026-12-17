using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;
using Imperium.Host.AI;

namespace Imperium.Client.Tests;

public class SpectatorClientTests
{
    private static SimHost Spectate(ulong seed = 42) => new(new NewWorldOptions(seed, 4, ImmutableArray<ControllerId>.Empty) { Spectator = true });

    /// <summary>Plays <paramref name="seconds"/> of wall time in frames of the given lengths, switching speed on the way, and returns the total ticks produced.</summary>
    private static long Play(SimClock clock, double frame, int frames, int[] speeds)
    {
        long ticks = 0;
        for (int i = 0; i < frames; i++)
        {
            if (i % 50 == 0) clock.SetSpeed(speeds[i / 50 % speeds.Length]);
            ticks += clock.Consume(frame);
        }
        return ticks;
    }

    [Fact]
    public void ChangingSpeedLosesNoTimeAndNeverExceedsTheCap()
    {
        var clock = new SimClock();
        long ticks = Play(clock, 1.0 / 60, 600, new[] { 1, 3, 2, 5, 4 });
        double expected = 0;
        for (int block = 0; block < 12; block++) expected += 50 / 60.0 * new[] { 1, 5, 2, 60, 15 }[block % 5];
        Assert.InRange(ticks, (long)expected - 12, (long)expected + 1);
    }

    [Fact]
    public void TheNumberOfTicksFedToTheHostDecidesTheWorldNotHowTheyAreSliced()
    {
        SimHost a = Spectate(3);
        SimHost b = Spectate(3);
        AIOrchestrator oa = AIOrchestrator.WithAdaptiveTax(a);
        AIOrchestrator ob = AIOrchestrator.WithAdaptiveTax(b);
        oa.Advance(300);
        var clock = new SimClock();
        clock.SetSpeed(5);
        long fed = 0;
        int frame = 0;
        while (fed < 300)
        {
            if (++frame % 7 == 0) clock.SetSpeed(1 + frame % 5);
            if (frame % 11 == 0) clock.Pause();
            if (frame % 11 == 3) clock.Resume();
            int ticks = (int)System.Math.Min(clock.Consume(0.03 + (frame % 5) * 0.2), 300 - fed);
            if (ticks > 0)
            {
                ob.Advance(ticks);
                fed += ticks;
            }
        }
        Assert.Equal(300, b.Tick);
        Assert.Equal(a.Server.World.StateHash, b.Server.World.StateHash);
    }

    [Fact]
    public void PauseOnEventsFindsTheFirstRecordedEventOfTheSpanJustRun()
    {
        SimHost host = Spectate(5);
        AIOrchestrator ai = AIOrchestrator.WithAdaptiveTax(host);
        ControllerId o = host.ObserverController!.Value;
        ai.Advance(1);
        long from = host.Tick;
        ai.Advance(10);
        Assert.Null(EventPause.FirstIn(host.History, o, from, host.Tick, HistoryImportanceLevel.Minor));
        long start = host.Tick;
        ai.Advance(60);
        HistoryEventView? hit = EventPause.FirstIn(host.History, o, start, host.Tick, HistoryImportanceLevel.Minor);
        Assert.NotNull(hit);
        Assert.Equal(HistoryEventKind.TaxRateChanged, hit!.Kind);
        Assert.InRange(hit.Tick, start, host.Tick - 1);
        Assert.Null(EventPause.FirstIn(host.History, o, start, host.Tick, HistoryImportanceLevel.Major));
        Assert.Null(EventPause.FirstIn(host.History, o, host.Tick, host.Tick, HistoryImportanceLevel.Minor));
    }

    [Fact]
    public void SpectatorBrowsesThePastAndComesBackToTheSameWorld()
    {
        SimHost host = Spectate(9);
        AIOrchestrator.WithAdaptiveTax(host).Advance(400);
        ControllerId o = host.ObserverController!.Value;
        ulong hash = host.Server.World.StateHash;
        var timeline = new HistoryTimeline();
        timeline.SetHorizon(host.Tick);
        timeline.Start();
        PoliticalMapView first = host.History.PoliticalMapAt(o, timeline.Cursor);
        timeline.SeekYear(2);
        PoliticalMapView mid = host.History.PoliticalMapAt(o, timeline.Cursor);
        timeline.End();
        PoliticalMapView now = host.History.PoliticalMapAt(o, timeline.Cursor);
        Assert.Equal(0, first.Tick);
        Assert.Equal(360, mid.Tick);
        Assert.False(timeline.ViewingPast);
        for (int i = 0; i < first.Provinces.Length; i++) Assert.Equal(host.SnapshotFor(o).Provinces[i].Owner, now.Provinces[i].Owner);
        Assert.Equal(hash, host.Server.World.StateHash);
        Assert.Equal(host.SnapshotFor(o).StateHash, hash);
    }
}
