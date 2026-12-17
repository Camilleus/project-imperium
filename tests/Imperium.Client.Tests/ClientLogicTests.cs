using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client.Tests;

public class MapGeometryTests
{
    private static WorldSnapshot Demo(ulong seed = 42) => new SimHost(new NewWorldOptions(seed, 4, ImmutableArray.Create(new ControllerId(1)))).Server.World;

    private static MapGeometry GeometryOf(WorldSnapshot s) => new(s.Map, p => s.Provinces[p - 1].Owner.Value);

    [Fact]
    public void EveryProvince_IsFoundAtItsCenterCellAndAtTheCenterPoint()
    {
        WorldSnapshot s = Demo();
        MapGeometry g = GeometryOf(s);
        foreach (ProvinceView p in s.Provinces)
        {
            Assert.Equal(p.Id.Value, g.ProvinceAt(p.CenterX, p.CenterY));
            Assert.Equal(p.Id.Value, g.ProvinceAtPoint(p.CenterX + 0.5, p.CenterY + 0.5));
        }
    }

    [Fact]
    public void OutsideTheMap_ThereIsNoProvince()
    {
        MapGeometry g = GeometryOf(Demo());
        Assert.Equal(0, g.ProvinceAt(-1, 0));
        Assert.Equal(0, g.ProvinceAt(0, 32));
        Assert.Equal(0, g.ProvinceAtPoint(-0.2, 3));
        Assert.Equal(0, g.ProvinceAtPoint(48.0, 3));
    }

    [Fact]
    public void BorderEdges_AreExactlyThePairsOfNeighbouringProvinces()
    {
        WorldSnapshot s = Demo();
        MapGeometry g = GeometryOf(s);
        var fromEdges = g.Edges.Select(e => (System.Math.Min(e.ProvinceA, e.ProvinceB), System.Math.Max(e.ProvinceA, e.ProvinceB))).Distinct().OrderBy(x => x).ToArray();
        var fromViews = s.Provinces.SelectMany(p => p.Neighbours.Select(n => (System.Math.Min(p.Id.Value, n.Value), System.Math.Max(p.Id.Value, n.Value)))).Distinct().OrderBy(x => x).ToArray();
        Assert.Equal(fromViews, fromEdges);
    }

    [Fact]
    public void CountryBorders_AreMarkedOnlyBetweenDifferentOwners()
    {
        WorldSnapshot s = Demo();
        MapGeometry g = GeometryOf(s);
        Assert.All(g.Edges, e => Assert.Equal(s.Provinces[e.ProvinceA - 1].Owner != s.Provinces[e.ProvinceB - 1].Owner, e.CountryBorder));
        Assert.Contains(g.Edges, e => e.CountryBorder);
        Assert.Contains(g.Edges, e => !e.CountryBorder);
    }

    [Fact]
    public void Outline_ContainsEveryEdgeOfThatProvinceOnly()
    {
        WorldSnapshot s = Demo();
        MapGeometry g = GeometryOf(s);
        foreach (ProvinceView p in s.Provinces)
        {
            IReadOnlyList<Edge> outline = g.OutlineOf(p.Id.Value);
            Assert.NotEmpty(outline);
            Assert.All(outline, e => Assert.True(e.ProvinceA == p.Id.Value || e.ProvinceB == p.Id.Value));
            Assert.Equal(g.Edges.Count(e => e.ProvinceA == p.Id.Value || e.ProvinceB == p.Id.Value), outline.Count);
        }
        Assert.Empty(g.OutlineOf(999));
    }
}

public class ViewFormatTests
{
    [Theory]
    [InlineData(0L, "0")]
    [InlineData(999L, "0")]
    [InlineData(1_234_567L, "1,234")]
    public void Money_ShowsWholeUnits(long milli, string expected) => Assert.Equal(expected, ViewFormat.Money(milli));

    [Theory]
    [InlineData(1000, "10.0%")]
    [InlineData(2550, "25.5%")]
    [InlineData(0, "0.0%")]
    public void Percent_FormatsBasisPoints(int bp, string expected) => Assert.Equal(expected, ViewFormat.Percent(bp));

    [Fact]
    public void Richness_AlwaysShowsFiveMarks()
    {
        Assert.Equal("●●●○○", ViewFormat.Richness(3));
        Assert.All(Enumerable.Range(1, 5), r => Assert.Equal(5, ViewFormat.Richness(r).Length));
    }

    [Fact]
    public void Date_UsesTheSnapshotCalendar()
    {
        var host = new SimHost(new NewWorldOptions(1, 4, ImmutableArray.Create(new ControllerId(1))));
        host.Advance(31);
        Assert.Equal("Year 1, month 2, day 2", ViewFormat.Date(host.Server.World));
    }

    [Fact]
    public void EveryRejectReason_HasAReadableText()
    {
        foreach (Reject reject in System.Enum.GetValues<Reject>()) Assert.False(string.IsNullOrWhiteSpace(ViewFormat.Describe(reject)));
    }

    [Fact]
    public void Title_CapitalisesTheFirstLetter() => Assert.Equal("Mountains", ViewFormat.Title("mountains"));
}

public class SimClockTests
{
    [Fact]
    public void StartsPaused_AndProducesNoTicks()
    {
        var clock = new SimClock();
        Assert.True(clock.Paused);
        Assert.Equal(0, clock.Consume(10));
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 1, 2)]
    [InlineData(3, 1, 5)]
    public void Speed_SetsDaysPerSecond(int speed, double seconds, int ticks)
    {
        var clock = new SimClock();
        clock.SetSpeed(speed);
        Assert.False(clock.Paused);
        Assert.Equal(ticks, clock.Consume(seconds));
    }

    [Theory]
    [InlineData(4, 15)]
    [InlineData(5, 60)]
    public void FastSpeeds_ProduceTheirRateAcrossNormalFrames(int speed, int ticksPerSecond)
    {
        var clock = new SimClock();
        clock.SetSpeed(speed);
        int total = 0;
        for (int i = 0; i < 60; i++) total += clock.Consume(1.0 / 60);
        Assert.InRange(total, ticksPerSecond - 1, ticksPerSecond);
    }

    [Fact]
    public void FractionalFrames_AccumulateWithoutLosingTime()
    {
        var clock = new SimClock();
        clock.SetSpeed(1);
        int total = 0;
        for (int i = 0; i < 60; i++) total += clock.Consume(1.0 / 60);
        Assert.InRange(total, 0, 1);
        for (int i = 0; i < 60; i++) total += clock.Consume(1.0 / 60);
        Assert.InRange(total, 1, 2);
    }

    [Fact]
    public void LongStalls_AreCappedPerFrame()
    {
        var clock = new SimClock();
        clock.SetSpeed(3);
        Assert.Equal(SimClock.MaxTicksPerFrame, clock.Consume(60));
        Assert.Equal(0, clock.Consume(0.01));
    }

    [Fact]
    public void Pause_StopsAndResumeContinues()
    {
        var clock = new SimClock();
        clock.SetSpeed(2);
        clock.Pause();
        Assert.Equal(0, clock.Consume(5));
        clock.Resume();
        Assert.Equal(2, clock.Consume(1));
        clock.TogglePause();
        Assert.True(clock.Paused);
        Assert.Equal(0, clock.DaysPerSecond);
    }

    [Fact]
    public void SetSpeed_RejectsUnknownSpeeds()
    {
        var clock = new SimClock();
        Assert.Throws<System.ArgumentOutOfRangeException>(() => clock.SetSpeed(0));
        Assert.Throws<System.ArgumentOutOfRangeException>(() => clock.SetSpeed(6));
    }
}
