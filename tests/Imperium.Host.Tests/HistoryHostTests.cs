using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

public class HistoryHostTests
{
    private static readonly ControllerId P1 = new(1);
    private static readonly HistoryFilter Everything = new() { Limit = int.MaxValue };

    private static SimHost Played(int days = 100)
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(P1)));
        host.Advance(3);
        host.Submit(new SetTaxRate(P1, new CountryId(1), 2200));
        host.Advance(10);
        host.Submit(new SetPublicSpending(P1, new CountryId(1), 400));
        host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 100, 1));
        host.Advance(days);
        return host;
    }

    private static string Dump(HistoryPage page) => string.Join("\n", page.Events.Select(e =>
        $"{e.Id}|{e.Tick}|{e.Kind}|{e.Primary.Value}|{string.Join(',', e.Data.Select(d => d.Key + "=" + d.Value))}|{e.SchemaVersion}"));

    [Fact]
    public void HostOffersAReadOnlyHistoryThroughTheApiInterface()
    {
        ISimHost host = Played(1);
        Assert.NotNull(host.History);
        Assert.Equal(host.Tick, host.History.Horizon);
        Assert.All(typeof(IHistoryBrowser).GetMethods(), m => Assert.DoesNotContain(m.Name, new[] { "Append", "Add", "Set", "Submit" }));
    }

    [Fact]
    public void PolicyCommandsBecomeEventsWithTheirOldAndNewValues()
    {
        SimHost host = Played(20);
        HistoryPage page = host.History.Events(P1, Everything);
        HistoryEventView tax = page.Events.Single(e => e.Kind == HistoryEventKind.TaxRateChanged);
        Assert.Equal(3, tax.Tick);
        Assert.Equal(1, tax.Primary.Value);
        Assert.Equal(1000, tax.Data.Single(d => d.Key == "old").Value);
        Assert.Equal(2200, tax.Data.Single(d => d.Key == "new").Value);
        Assert.Equal(HistoryCategories.Policy, tax.Category);
        Assert.Equal(1, tax.Year);
        Assert.Equal(1, tax.Month);
        Assert.Equal(4, tax.Day);
        Assert.Contains(page.Events, e => e.Kind == HistoryEventKind.PublicSpendingChanged);
        Assert.Contains(page.Events, e => e.Kind == HistoryEventKind.GovernmentPurchasesChanged);
        Assert.Equal(page.Total, page.Events.Length);
    }

    [Fact]
    public void ReplayingTheCommandLogReproducesTheSameRegisterWithoutDuplicates()
    {
        SimHost original = Played();
        var replayed = new SimHost(original.Options);
        foreach (LoggedCommand entry in original.CommandLog)
        {
            if (replayed.Tick < entry.Tick) replayed.Advance((int)(entry.Tick - replayed.Tick));
            replayed.Replay(entry);
        }
        replayed.Advance((int)(original.Tick - replayed.Tick));
        string a = Dump(original.History.Events(P1, Everything));
        Assert.Equal(a, Dump(replayed.History.Events(P1, Everything)));
        Assert.Equal(original.Server.World.StateHash, replayed.Server.World.StateHash);
        long[] ids = original.History.Events(P1, Everything).Events.Select(e => e.Id).ToArray();
        Assert.Equal(ids.Distinct().Count(), ids.Length);
        Assert.Equal(ids.OrderBy(i => i), ids);
    }

    [Fact]
    public void HistorySurvivesSaveAndLoadAndKeepsGrowingIdentically()
    {
        SimHost original = Played();
        SimHost loaded = SaveGame.Load(SaveGame.Save(original));
        Assert.Equal(Dump(original.History.Events(P1, Everything)), Dump(loaded.History.Events(P1, Everything)));
        Assert.Equal(original.History.Horizon, loaded.History.Horizon);

        original.Submit(new SetTaxRate(P1, new CountryId(1), 1500));
        loaded.Submit(new SetTaxRate(P1, new CountryId(1), 1500));
        original.Advance(40);
        loaded.Advance(40);
        Assert.Equal(Dump(original.History.Events(P1, Everything)), Dump(loaded.History.Events(P1, Everything)));
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
    }

    [Fact]
    public void BrowsingTheHistoryNeverChangesTheRunningGame()
    {
        SimHost browsed = Played(40);
        SimHost untouched = Played(40);
        ulong hash = browsed.Server.World.StateHash;
        int logged = browsed.CommandLog.Count;
        int pending = browsed.PendingCommands.Count;
        for (int i = 0; i < 25; i++)
        {
            browsed.History.Events(P1, Everything);
            browsed.History.PoliticalMapAt(P1, i % (browsed.Tick + 1));
            browsed.History.ProvinceHistory(P1, new ProvinceId(1 + i % 5));
            browsed.History.Buckets(P1, Everything, 30);
            browsed.History.Event(P1, 1 + i);
        }
        Assert.Equal(hash, browsed.Server.World.StateHash);
        Assert.Equal(logged, browsed.CommandLog.Count);
        Assert.Equal(pending, browsed.PendingCommands.Count);

        browsed.Advance(200);
        untouched.Advance(200);
        Assert.Equal(untouched.Server.World.StateHash, browsed.Server.World.StateHash);
        Assert.Equal(Dump(untouched.History.Events(P1, Everything)), Dump(browsed.History.Events(P1, Everything)));
    }

    [Fact]
    public void ViewersSeeOnlyPublicFactsAndTheirOwnCountrysPolicies()
    {
        var host = new SimHost(new NewWorldOptions(9, 3, ImmutableArray.Create(P1)));
        host.Submit(new SetTaxRate(P1, new CountryId(1), 1700));
        host.Submit(new SetTaxRate(new ControllerId(2), new CountryId(2), 1800));
        host.Advance(2);
        HistoryPage mine = host.History.Events(P1, Everything);
        Assert.Equal(3, mine.Events.Count(e => e.Kind == HistoryEventKind.CountryFounded));
        Assert.Single(mine.Events, e => e.Kind == HistoryEventKind.TaxRateChanged);
        Assert.All(mine.Events.Where(e => e.Kind == HistoryEventKind.TaxRateChanged), e => Assert.Equal(1, e.Primary.Value));
        Assert.Equal(mine.Total, mine.Events.Length);
        HistoryPage rival = host.History.Events(new ControllerId(2), Everything);
        Assert.Equal(1800, rival.Events.Single(e => e.Kind == HistoryEventKind.TaxRateChanged).Data.Single(d => d.Key == "new").Value);
        Assert.Null(host.History.Event(P1, rival.Events.Single(e => e.Kind == HistoryEventKind.TaxRateChanged).Id));
        Assert.Throws<ArgumentException>(() => host.History.Events(new ControllerId(99), Everything));
    }

    [Fact]
    public void FilterPagingAndBucketsWork()
    {
        SimHost host = Played(100);
        HistoryPage onlyCountry2 = host.History.Events(P1, new HistoryFilter { Country = new CountryId(2) });
        Assert.All(onlyCountry2.Events, e => Assert.Equal(2, e.Primary.Value));
        HistoryPage major = host.History.Events(P1, new HistoryFilter { MinImportance = HistoryImportanceLevel.Major });
        Assert.All(major.Events, e => Assert.Equal(HistoryEventKind.CountryFounded, e.Kind));
        HistoryPage paged = host.History.Events(P1, new HistoryFilter { Skip = 1, Limit = 2 });
        Assert.Equal(2, paged.Events.Length);
        Assert.True(paged.Total > 2);
        ImmutableArray<HistoryBucketView> buckets = host.History.Buckets(P1, Everything, 30);
        Assert.Equal(host.History.Events(P1, Everything).Total, buckets.Sum(b => b.Count));
        Assert.Equal(0, buckets[0].StartTick);
        Assert.Equal(HistoryImportanceLevel.Major, buckets[0].TopImportance);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.History.Buckets(P1, Everything, 0));
    }

    [Fact]
    public void PoliticalMapAtEveryTickMatchesTheSnapshotBecauseNoMechanicMovesBorders()
    {
        SimHost host = Played(60);
        WorldSnapshot now = host.SnapshotFor(P1);
        foreach (long tick in new long[] { 0, 1, host.Tick / 2, host.Tick })
        {
            PoliticalMapView map = host.History.PoliticalMapAt(P1, tick);
            Assert.Equal(tick, map.Tick);
            Assert.Equal(now.Provinces.Length, map.Provinces.Length);
            for (int i = 0; i < map.Provinces.Length; i++)
            {
                Assert.Equal(now.Provinces[i].Owner, map.Provinces[i].Owner);
                Assert.Equal(now.Provinces[i].Owner, map.Provinces[i].Controller);
                Assert.True(map.Provinces[i].Integrated);
            }
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => host.History.PoliticalMapAt(P1, host.Tick + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => host.History.PoliticalMapAt(P1, -1));
    }

    [Fact]
    public void ProvinceHistoryStartsAtGenesisAndIsEmptyWhileNothingChangesHands()
    {
        SimHost host = Played(10);
        ProvinceHistoryView history = host.History.ProvinceHistory(P1, new ProvinceId(1));
        Assert.Equal(host.SnapshotFor(P1).Provinces[0].Owner, history.Genesis.Owner);
        Assert.Empty(history.Changes);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.History.ProvinceHistory(P1, new ProvinceId(0)));
    }
}
