using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client.Tests;

public class HistoryTimelineTests
{
    private static HistoryTimeline At(long horizon)
    {
        var t = new HistoryTimeline();
        t.SetHorizon(horizon);
        return t;
    }

    [Fact]
    public void CalendarConstantsMatchTheSimulationCalendar()
    {
        Assert.Equal(Imperium.Core.Time.GameDate.DaysPerYear, HistoryTimeline.TicksPerYear);
        Assert.Equal(Imperium.Core.Time.GameDate.DaysPerMonth, HistoryTimeline.TicksPerMonth);
        Assert.Equal(0, HistoryTimeline.TickOfYear(1));
        Assert.Equal(360 * 4, HistoryTimeline.TickOfYear(5));
        Assert.Equal(5, HistoryTimeline.YearOfTick(360 * 4 + 7));
    }

    [Fact]
    public void ARestingCursorFollowsThePresentButAScrubbedOneStaysInThePast()
    {
        HistoryTimeline t = At(100);
        Assert.Equal(100, t.Cursor);
        Assert.False(t.ViewingPast);
        t.SetHorizon(130);
        Assert.Equal(130, t.Cursor);
        t.Seek(40);
        Assert.True(t.ViewingPast);
        t.SetHorizon(500);
        Assert.Equal(40, t.Cursor);
        Assert.Equal(500, t.RangeTo);
    }

    [Fact]
    public void CursorMovesFreelyBothWaysAndIsClamped()
    {
        HistoryTimeline t = At(2000);
        t.SeekYear(3);
        Assert.Equal(720, t.Cursor);
        t.StepYears(-1);
        Assert.Equal(360, t.Cursor);
        t.StepMonths(5);
        Assert.Equal(510, t.Cursor);
        t.Step(-100000);
        Assert.Equal(0, t.Cursor);
        t.Step(100000);
        Assert.Equal(2000, t.Cursor);
        t.Start();
        Assert.Equal(0, t.Cursor);
        t.End();
        Assert.Equal(2000, t.Cursor);
    }

    [Fact]
    public void RangeLimitsBrowsingAndOrdersItsEnds()
    {
        HistoryTimeline t = At(3000);
        t.SetRange(2000, 500);
        Assert.Equal((500, 2000), (t.RangeFrom, t.RangeTo));
        Assert.Equal(2000, t.Cursor);
        t.Seek(10);
        Assert.Equal(500, t.Cursor);
        t.Seek(99999);
        Assert.Equal(2000, t.Cursor);
        t.SetRange(-50, 99999);
        Assert.Equal((0, 3000), (t.RangeFrom, t.RangeTo));
        t.ClearRange();
        Assert.Equal((0, 3000), (t.RangeFrom, t.RangeTo));
    }

    [Fact]
    public void ZoomKeepsTheWindowInsideTheRangeAndWiderThanAMonth()
    {
        HistoryTimeline t = At(3600);
        t.Zoom(4, 1800);
        Assert.Equal(900, t.WindowTo - t.WindowFrom);
        Assert.True(t.WindowFrom <= 1800 && t.WindowTo >= 1800);
        t.Zoom(1000, 0);
        Assert.Equal(HistoryTimeline.MinWindow, t.WindowTo - t.WindowFrom);
        Assert.Equal(0, t.WindowFrom);
        t.Zoom(0.0001, 3600);
        Assert.Equal((0, 3600), (t.WindowFrom, t.WindowTo));
        t.Zoom(10, 3600);
        Assert.Equal(3600, t.WindowTo);
        t.Pan(-100000);
        Assert.Equal(0, t.WindowFrom);
        t.Pan(100000);
        Assert.Equal(3600, t.WindowTo);
        t.ResetZoom();
        Assert.Equal((0, 3600), (t.WindowFrom, t.WindowTo));
        Assert.Throws<ArgumentOutOfRangeException>(() => t.Zoom(0, 5));
    }

    [Fact]
    public void SeekingOutsideTheWindowScrollsTheWindow()
    {
        HistoryTimeline t = At(3600);
        t.Zoom(10, 100);
        long span = t.WindowTo - t.WindowFrom;
        t.Seek(3000);
        Assert.True(t.WindowFrom <= 3000 && t.WindowTo >= 3000);
        Assert.Equal(span, t.WindowTo - t.WindowFrom);
    }

    [Fact]
    public void PlaybackRunsBackwardAndForwardAndStopsAtTheEnds()
    {
        HistoryTimeline t = At(1000);
        t.SetSpeed(2);
        long perSecond = t.TicksPerSecondNow;
        t.Play(-1);
        Assert.True(t.Playing);
        Assert.Equal(-perSecond, t.Advance(1));
        Assert.Equal(1000 - perSecond, t.Cursor);
        t.Advance(1000);
        Assert.Equal(0, t.Cursor);
        Assert.False(t.Playing);
        t.Play(-1);
        Assert.False(t.Playing);
        t.Play(1);
        Assert.Equal(perSecond, t.Advance(1));
        t.Pause();
        Assert.Equal(0, t.Advance(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => t.Play(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => t.SetSpeed(99));
    }

    [Fact]
    public void PlaybackCanStopOnTheFirstEventItPasses()
    {
        HistoryTimeline t = At(2000);
        t.Seek(100);
        t.StopAtEvents = true;
        t.SetSpeed(4);
        long[] events = { 50, 400, 900 };
        t.Play(1);
        t.Advance(1, events);
        Assert.Equal(401, t.Cursor);
        Assert.False(t.Playing);
        t.Seek(1500);
        t.Play(-1);
        t.Advance(5, events);
        Assert.Equal(901, t.Cursor);
    }

    [Fact]
    public void MarkersJumpBetweenEventsAndJumpToStopsPlayback()
    {
        HistoryTimeline t = At(2000);
        long[] events = { 10, 400, 900 };
        t.Seek(401);
        Assert.Equal(11, t.PreviousMarker(events));
        Assert.Equal(901, t.NextMarker(events));
        t.Seek(0);
        Assert.Null(t.PreviousMarker(events));
        t.Seek(2000);
        Assert.Null(t.NextMarker(events));
        t.Play(-1);
        t.JumpTo(new HistoryEventView(5, 400, 2, 2, 11, HistoryEventKind.TaxRateChanged, HistoryCategories.Policy, HistoryImportanceLevel.Minor, new CountryId(1), ImmutableArray<CountryId>.Empty, ImmutableArray<ProvinceId>.Empty, ImmutableArray<int>.Empty, 0, 0, ImmutableArray<HistoryFieldView>.Empty, 1));
        Assert.False(t.Playing);
        Assert.Equal(401, t.Cursor);
    }

    [Fact]
    public void ScrubbingTheTimelineAgainstARealHostLeavesTheGameUntouched()
    {
        var player = new ControllerId(1);
        var host = new SimHost(new NewWorldOptions(5, 3, ImmutableArray.Create(player)));
        host.Advance(10);
        host.Submit(new SetTaxRate(player, new CountryId(1), 1900));
        host.Advance(400);
        ulong hash = host.Server.World.StateHash;
        HistoryTimeline t = At(host.Tick);
        for (long tick = host.Tick; tick >= 0; tick -= 17)
        {
            t.Seek(tick);
            PoliticalMapView map = host.History.PoliticalMapAt(player, t.Cursor);
            Assert.Equal(t.Cursor, map.Tick);
        }
        Assert.Equal(hash, host.Server.World.StateHash);
        Assert.Equal(host.Tick, host.History.Horizon);
    }

    [Fact]
    public void ChronicleLinesCarryTheRecordedNumbers()
    {
        var player = new ControllerId(1);
        var host = new SimHost(new NewWorldOptions(5, 3, ImmutableArray.Create(player)));
        host.Submit(new SetTaxRate(player, new CountryId(1), 1900));
        host.Submit(new SetPublicSpending(player, new CountryId(1), 250));
        host.Submit(new SetGovernmentPurchases(player, new CountryId(1), 100, 1));
        host.Advance(1);
        HistoryPage page = host.History.Events(player, new HistoryFilter { Limit = 50 });
        string[] lines = page.Events.Select(e => HistoryFormat.Line(e, c => "Country " + c.Value)).ToArray();
        Assert.Contains("Country 1 was founded.", lines);
        Assert.Contains("Country 1 changed its tax rate from 10.0% to 19.0%.", lines);
        Assert.Contains(lines, l => l.Contains("25%") && l.Contains("public spending"));
        Assert.Contains(lines, l => l.Contains("purchases") && l.Contains("10%"));
        Assert.Contains("Country 1: tax 10.0% → 19.0%", page.Events.Select(e => HistoryFormat.Short(e, c => "Country " + c.Value)));
        Assert.Equal("Y3 M07", HistoryFormat.ShortDate(360 * 2 + 30 * 6 + 4));
        Assert.Equal("Y1 M01 D01", HistoryFormat.Date(page.Events[0]));
        Assert.Equal("Year 2, month 2, day 3", HistoryFormat.Date(360 + 30 + 2));
    }
}
