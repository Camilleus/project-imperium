using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Sim;
using Imperium.Sim.History;

namespace Imperium.Sim.Tests;

public class HistoryTests
{
    private static Simulation Create(ulong seed = 42, int countries = 3) =>
        Simulation.Create(new WorldParams(seed, countries, ImmutableArray.Create(1)));

    private static ImmutableArray<int> Of(params int[] values) => values.ToImmutableArray();

    [Fact]
    public void EveryCountryIsFoundedAtTickZeroWithDenseIds()
    {
        Simulation sim = Create(countries: 4);
        HistoryArchive h = sim.History;
        Assert.Equal(4, h.Count);
        for (int i = 0; i < 4; i++)
        {
            HistoryEvent e = h[i];
            Assert.Equal(i + 1, e.Id);
            Assert.Equal(0, e.Tick);
            Assert.Equal(HistoryEventType.CountryFounded, e.Type);
            Assert.Equal(i + 1, e.PrimaryCountryId);
            Assert.Same(e, h.Find(e.Id));
        }
        Assert.Null(h.Find(0));
        Assert.Null(h.Find(5));
    }

    [Fact]
    public void AppliedPolicyChangeIsRecordedAtTheTickItWasApplied()
    {
        Simulation sim = Create();
        sim.RunTick(Array.Empty<SimInput>());
        sim.RunTick(Array.Empty<SimInput>());
        sim.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 2500) });
        HistoryEvent e = sim.History[sim.History.Count - 1];
        Assert.Equal(HistoryEventType.TaxRateChanged, e.Type);
        Assert.Equal(2, e.Tick);
        Assert.Equal(1, e.PrimaryCountryId);
        Assert.Equal(2500, e.Field("new"));
        Assert.Equal(1000, e.Field("old"));
        Assert.Equal(1, e.SchemaVersion);
    }

    [Fact]
    public void RejectedAndUnchangedCommandsLeaveNoTrace()
    {
        Simulation sim = Create();
        int before = sim.History.Count;
        sim.RunTick(new SimInput[]
        {
            new SetTaxRateCommand(1, 1, 99999),
            new SetTaxRateCommand(2, 1, 100),
            new SetTaxRateCommand(1, 1, 1000),
            new SetPublicSpendingCommand(1, 1, 1000),
            new SetGovernmentPurchasesCommand(1, 1, 0, 0),
        });
        Assert.Equal(before, sim.History.Count);
    }

    [Fact]
    public void SameSeedAndCommandsGiveTheSameRegisterAndHash()
    {
        Simulation a = Run();
        Simulation b = Run();
        Assert.Equal(a.History.Count, b.History.Count);
        for (int i = 0; i < a.History.Count; i++)
        {
            Assert.Equal(a.History[i].Id, b.History[i].Id);
            Assert.Equal(a.History[i].Tick, b.History[i].Tick);
            Assert.Equal(a.History[i].Type, b.History[i].Type);
            Assert.True(a.History[i].Data.SequenceEqual(b.History[i].Data));
        }
        Assert.Equal(a.StateHash(), b.StateHash());

        static Simulation Run()
        {
            Simulation sim = Create(7);
            for (int t = 0; t < 70; t++)
            {
                sim.RunTick(t % 17 == 3 ? new SimInput[] { new SetTaxRateCommand(1, 1, 1000 + t * 10), new SetPublicSpendingCommand(2, 2, 300 + t) } : Array.Empty<SimInput>());
            }
            return sim;
        }
    }

    [Fact]
    public void RegisterIsAppendOnlyOrderedByTickAndId()
    {
        Simulation sim = Create();
        for (int t = 0; t < 40; t++) sim.RunTick(t % 5 == 0 ? new SimInput[] { new SetTaxRateCommand(1, 1, 500 + t) } : Array.Empty<SimInput>());
        for (int i = 1; i < sim.History.Count; i++)
        {
            Assert.Equal(sim.History[i - 1].Id + 1, sim.History[i].Id);
            Assert.True(sim.History[i - 1].Tick <= sim.History[i].Tick);
        }
    }

    [Fact]
    public void ChangingTheHistoryChangesTheStateHash()
    {
        Simulation a = Create();
        Simulation b = Create();
        a.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 1500) });
        a.RunTick(new SimInput[] { new SetTaxRateCommand(1, 1, 1000) });
        b.RunTick(Array.Empty<SimInput>());
        b.RunTick(Array.Empty<SimInput>());
        Assert.NotEqual(a.History.Count, b.History.Count);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }

    [Fact]
    public void QueryFiltersByCountryCategoryImportanceAndRange()
    {
        Simulation sim = Create();
        for (int t = 0; t < 30; t++)
        {
            sim.RunTick(t == 5 ? new SimInput[] { new SetTaxRateCommand(1, 1, 1100), new SetTaxRateCommand(2, 2, 1200) }
                : t == 20 ? new SimInput[] { new SetTaxRateCommand(1, 1, 1300) } : Array.Empty<SimInput>());
        }
        HistoryArchive h = sim.History;
        Assert.Equal(3, h.Query(new HistoryQuery { CountryId = 1 }).Length);
        Assert.Equal(2, h.Query(new HistoryQuery { CountryId = 1, Categories = HistoryCategory.Policy }).Length);
        Assert.Equal(3, h.Query(new HistoryQuery { Categories = HistoryCategory.Country }).Length);
        Assert.Equal(3, h.Query(new HistoryQuery { MinImportance = HistoryImportance.Major }).Length);
        Assert.Equal(2, h.Query(new HistoryQuery { FromTick = 5, ToTick = 5 }).Length);
        Assert.Single(h.Query(new HistoryQuery { FromTick = 6 }));
        Assert.Equal(2, h.Query(new HistoryQuery { Skip = 1, Limit = 2, CountryId = 1 }).Length);
        Assert.Empty(h.Query(new HistoryQuery { ProvinceId = 1 }));
        Assert.Empty(h.Query(new HistoryQuery { RulerId = 1 }));
        Assert.Empty(h.Query(new HistoryQuery { Limit = 0 }));
        Assert.Equal(6, h.CountMatching(new HistoryQuery()));
    }

    private static HistoryArchive Archive(params (long Tick, HistoryEventType Type, int Country, int[] Provinces)[] events)
    {
        var archive = new HistoryArchive();
        foreach ((long tick, HistoryEventType type, int country, int[] provinces) in events) archive.Append(tick, type, country, provinces: provinces.ToImmutableArray());
        return archive;
    }

    [Fact]
    public void OccupationIsNotOwnershipAndIntegrationIsNotOccupation()
    {
        var timeline = new TerritorialTimeline(Of(1, 1, 2));
        HistoryArchive archive = Archive(
            (10, HistoryEventType.ProvinceOccupied, 2, new[] { 1 }),
            (20, HistoryEventType.ProvinceTransferred, 2, new[] { 1 }),
            (30, HistoryEventType.ProvinceIntegrated, 2, new[] { 1 }));
        timeline.Sync(archive);

        Assert.Equal(new ProvinceStatus(1, 1, true), timeline.StatusAt(1, 10));
        ProvinceStatus occupied = timeline.StatusAt(1, 11);
        Assert.Equal(1, occupied.Owner);
        Assert.Equal(2, occupied.Controller);
        Assert.True(occupied.Occupied);
        Assert.True(occupied.Integrated);

        ProvinceStatus transferred = timeline.StatusAt(1, 21);
        Assert.Equal(new ProvinceStatus(2, 2, false), transferred);
        Assert.False(transferred.Occupied);
        Assert.Equal(new ProvinceStatus(2, 2, true), timeline.StatusAt(1, 31));
        Assert.Equal(new ProvinceStatus(1, 1, true), timeline.StatusAt(2, 0));
        Assert.Equal(new ProvinceStatus(2, 2, true), timeline.StatusAt(3, 1000));
    }

    [Fact]
    public void LiberationEndsOccupationWithoutChangingTheOwner()
    {
        var timeline = new TerritorialTimeline(Of(1, 2));
        timeline.Sync(Archive(
            (5, HistoryEventType.ProvinceOccupied, 2, new[] { 1 }),
            (9, HistoryEventType.ProvinceLiberated, 1, new[] { 1 })));
        Assert.Equal(2, timeline.StatusAt(1, 6).Controller);
        Assert.Equal(new ProvinceStatus(1, 1, true), timeline.StatusAt(1, 10));
    }

    [Fact]
    public void ChangeAtTickTIsVisibleOnlyFromSnapshotTPlusOne()
    {
        var timeline = new TerritorialTimeline(Of(1));
        timeline.Sync(Archive((7, HistoryEventType.ProvinceTransferred, 2, new[] { 1 })));
        Assert.Equal(1, timeline.StateAt(7)[0].Owner);
        Assert.Equal(2, timeline.StateAt(8)[0].Owner);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(64)]
    [InlineData(256)]
    public void CheckpointedLookupEqualsReplayFromGenesisForEveryTick(int interval)
    {
        const int provinces = 40;
        const int tickSpan = 600;
        var rng = new System.Random(12345);
        var archive = new HistoryArchive();
        var owners = new int[provinces];
        for (int i = 0; i < provinces; i++) owners[i] = 1 + i % 5;
        var naive = new TerritorialTimeline(owners.ToImmutableArray(), int.MaxValue);
        long tick = 0;
        for (int n = 0; n < 700; n++)
        {
            tick += rng.Next(0, 3);
            if (tick >= tickSpan) break;
            var type = (HistoryEventType)(200 + rng.Next(0, 4));
            archive.Append(tick, type, 1 + rng.Next(0, 5), provinces: Of(1 + rng.Next(0, provinces)));
        }
        var fast = new TerritorialTimeline(owners.ToImmutableArray(), interval);
        fast.Sync(archive);
        naive.Sync(archive);
        Assert.True(fast.CheckpointCount > 0 || interval > fast.TerritorialEventCount);
        for (long t = 0; t <= tickSpan; t++)
        {
            Assert.True(naive.StateAt(t).SequenceEqual(fast.StateAt(t)), $"tick {t}");
            Assert.Equal(fast.StateAt(t)[7], fast.StatusAt(8, t));
        }
    }

    [Fact]
    public void ProvinceChangesListEveryHolderInOrder()
    {
        var timeline = new TerritorialTimeline(Of(1, 1));
        timeline.Sync(Archive(
            (3, HistoryEventType.ProvinceOccupied, 2, new[] { 2 }),
            (4, HistoryEventType.ProvinceOccupied, 3, new[] { 1 }),
            (8, HistoryEventType.ProvinceTransferred, 2, new[] { 2 })));
        ImmutableArray<ProvinceChange> changes = timeline.ChangesOf(2);
        Assert.Equal(new long[] { 3, 8 }, changes.Select(c => c.Tick));
        Assert.Equal(new ProvinceStatus(1, 1, true), changes[0].Before);
        Assert.Equal(new ProvinceStatus(2, 2, false), changes[1].After);
        Assert.Equal(3, timeline.ChangesOf(1).Single().After.Controller);
    }

    [Fact]
    public void TimelineFollowsAGrowingArchiveWithoutRereadingEvents()
    {
        var archive = new HistoryArchive();
        var timeline = new TerritorialTimeline(Of(1), 2);
        archive.Append(1, HistoryEventType.ProvinceTransferred, 2, provinces: Of(1));
        timeline.Sync(archive);
        archive.Append(3, HistoryEventType.ProvinceTransferred, 3, provinces: Of(1));
        timeline.Sync(archive);
        timeline.Sync(archive);
        Assert.Equal(2, timeline.TerritorialEventCount);
        Assert.Equal(1, timeline.CheckpointCount);
        Assert.Equal(3, timeline.StateAt(4)[0].Owner);
        Assert.Equal(2, timeline.StateAt(3)[0].Owner);
    }

    [Fact]
    public void AppendRejectsOutOfOrderTicks()
    {
        var archive = new HistoryArchive();
        archive.Append(5, HistoryEventType.CountryFounded, 1);
        Assert.Throws<InvalidOperationException>(() => archive.Append(4, HistoryEventType.CountryFounded, 2));
    }

    [Fact]
    public void CatalogMarksOnlyRealMechanicsAsEmitted()
    {
        Assert.True(HistoryCatalog.Of(HistoryEventType.CountryFounded).Emitted);
        Assert.True(HistoryCatalog.Of(HistoryEventType.TaxRateChanged).Emitted);
        Assert.False(HistoryCatalog.Of(HistoryEventType.ProvinceTransferred).Emitted);
        foreach (HistoryEventType type in Enum.GetValues<HistoryEventType>()) Assert.True(HistoryCatalog.Of(type).SchemaVersion >= 1);
    }
}
