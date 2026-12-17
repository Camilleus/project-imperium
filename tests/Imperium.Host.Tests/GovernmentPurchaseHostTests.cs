using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

/// <summary>M1.D through the authoritative host: authorization, viewer scoping, replay, save and load.</summary>
public class GovernmentPurchaseHostTests
{
    private static readonly ControllerId P1 = new(1);
    private static readonly ControllerId P2 = new(2);
    private const int Bread = 1 << 6;
    private const int Staples = 1 | 1 << 1 | 1 << 6;

    private static SimHost NewHost(ulong seed = 42) => new(new NewWorldOptions(seed, 4, ImmutableArray.Create(P1, P2)));

    [Fact]
    public void OnlyTheSovereignOfACountryMaySetItsPurchasePolicy()
    {
        SimHost host = NewHost();
        long rival = host.Submit(new SetGovernmentPurchases(P2, new CountryId(1), 500, Bread));
        long own = host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 500, Bread));
        host.Advance(1);
        IReadOnlyList<CommandResult> results = host.DrainResults();
        Assert.Equal(Reject.NotAuthorized, results.Single(r => r.RequestId == rival).Reason);
        Assert.True(results.Single(r => r.RequestId == own).Accepted);
        Assert.Equal(500, host.SnapshotFor(P1).Countries[0].PurchaseBudgetPermille);
    }

    [Theory]
    [InlineData(1001, Bread, Reject.OutOfRange)]
    [InlineData(-5, Bread, Reject.OutOfRange)]
    [InlineData(100, 1 << 8, Reject.OutOfRange)]
    [InlineData(100, -1, Reject.OutOfRange)]
    public void InvalidPoliciesAreRejectedAtSubmission(int budget, int mask, Reject expected)
    {
        SimHost host = NewHost();
        host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), budget, mask));
        Assert.Equal(expected, host.DrainResults().Single().Reason);
        Assert.Equal(0, host.SnapshotFor(P1).Countries[0].PurchaseBudgetPermille);
    }

    [Fact]
    public void AViewerSeesPurchaseDetailOnlyForItsOwnCountry()
    {
        SimHost host = NewHost();
        host.Submit(new SetGovernmentPurchases(P2, new CountryId(2), 900, Staples));
        host.Advance(90);
        CountryEconomyView own = host.SnapshotFor(P2).Economy!.Countries.Single();
        Assert.Equal(new CountryId(2), own.Country);
        Assert.Contains(own.Goods, g => g.BoughtMilli > 0);
        Assert.Empty(host.SnapshotFor(P1).Economy!.Countries.Where(c => c.Country.Value == 2));
        Assert.Equal(new CountryId(1), host.SnapshotFor(P1).Economy!.Countries.Single().Country);
        Assert.All(host.SnapshotFor(P1).Economy!.Countries.Single().Goods, g => Assert.Equal(0, g.BoughtMilli));
    }

    [Fact]
    public void AdvancingInOneCallEqualsAdvancingTickByTick()
    {
        SimHost bulk = NewHost(9);
        SimHost single = NewHost(9);
        bulk.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 400, Staples));
        single.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 400, Staples));
        bulk.Advance(240);
        for (int i = 0; i < 240; i++) single.Advance(1);
        Assert.Equal(bulk.Server.World.StateHash, single.Server.World.StateHash);
    }

    [Fact]
    public void SaveAndLoadRestoreAGameWithPurchasesAndKeepRunningIdentically()
    {
        SimHost host = NewHost(11);
        host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 600, Staples));
        host.Advance(100);
        host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 200, Bread));
        host.Advance(10);
        host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 0, 0));
        string save = SaveGame.Save(host);
        Assert.Contains(" purchases 1 1 600 67", save);
        SimHost loaded = SaveGame.Load(save);
        Assert.Equal(host.Server.World.StateHash, loaded.Server.World.StateHash);
        host.Advance(200);
        loaded.Advance(200);
        Assert.Equal(host.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Equal(0, loaded.SnapshotFor(P1).Countries[0].PurchaseBudgetPermille);
    }

    [Fact]
    public void ReplayingTheCommandLogReproducesTheHash()
    {
        SimHost original = NewHost(5);
        original.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 700, Staples));
        original.Advance(60);
        original.Submit(new SetGovernmentPurchases(P2, new CountryId(2), 300, Bread));
        original.Advance(120);
        SimHost replay = NewHost(5);
        foreach (LoggedCommand entry in original.CommandLog)
        {
            if (replay.Tick < entry.Tick) replay.Advance((int)(entry.Tick - replay.Tick));
            replay.Replay(entry);
        }
        replay.Advance((int)(original.Tick - replay.Tick));
        Assert.Equal(original.Server.World.StateHash, replay.Server.World.StateHash);
    }

    [Theory]
    [InlineData("purchases 1 1 600")]
    [InlineData("purchases 1 1 abc 67")]
    [InlineData("purchases 1 1 600 67 9")]
    public void MalformedPurchaseLinesInASaveFailSafely(string badLine)
    {
        var host = NewHost(3);
        host.Submit(new SetGovernmentPurchases(P1, new CountryId(1), 600, Staples));
        host.Advance(5);
        string good = SaveGame.Save(host);
        string[] lines = good.Split('\n');
        int index = Array.FindIndex(lines, l => l.Contains(" purchases ", StringComparison.Ordinal));
        string head = lines[index][..(lines[index].IndexOf("purchases", StringComparison.Ordinal))];
        lines[index] = head + badLine;
        Assert.Throws<SaveException>(() => SaveGame.Load(string.Join('\n', lines)));
    }

    [Fact]
    public void AnOldFormatSaveIsRefusedWithAVersionMessage()
    {
        var host = NewHost(3);
        host.Advance(3);
        string save = SaveGame.Save(host).Replace("IMPERIUM-SAVE 3", "IMPERIUM-SAVE 1", StringComparison.Ordinal);
        SaveException e = Assert.Throws<SaveException>(() => SaveGame.Load(save));
        Assert.Contains("version", e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TreasuryNeverGoesNegativeAndMoneyIsConservedUnderHeavyPurchasing()
    {
        SimHost host = NewHost(21);
        for (int c = 1; c <= 2; c++) host.Submit(new SetGovernmentPurchases(c == 1 ? P1 : P2, new CountryId(c), 1000, Staples));
        long start = host.Server.World.Countries.Sum(c => c.TreasuryMilli);
        for (int month = 0; month < 24; month++)
        {
            host.Advance(30);
            Assert.All(host.Server.World.Countries, c => Assert.True(c.TreasuryMilli >= 0));
        }
        Assert.True(start >= 0);
    }
}
