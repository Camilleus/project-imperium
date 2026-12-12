using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;
using Xunit;

namespace Imperium.Host.Tests;

public class WorldSnapshotTests
{
    private static readonly ControllerId P1 = new(1);

    private static SimHost NewHost(ulong seed = 42, int countries = 4) => new(new NewWorldOptions(seed, countries, ImmutableArray.Create(P1)));

    [Fact]
    public void NewWorld_PublishesTheDemoWorldInItsFirstSnapshot()
    {
        WorldSnapshot s = NewHost().Server.World;
        Assert.Equal(4, s.Countries.Length);
        Assert.Equal(24, s.Provinces.Length);
        Assert.Equal(14, s.Settlements.Length);
        Assert.Equal(12, s.Goods.Length);
        Assert.Equal(48 * 32, s.Map.CellProvince.Length);
    }

    [Fact]
    public void Snapshot_IsInternallyConsistent()
    {
        WorldSnapshot s = NewHost(7).Server.World;
        var provinceIds = s.Provinces.Select(p => p.Id).ToHashSet();
        var countryIds = s.Countries.Select(c => c.Id).ToHashSet();
        Assert.Equal(s.Provinces.Length, provinceIds.Count);
        Assert.All(s.Provinces, p =>
        {
            Assert.Contains(p.Owner, countryIds);
            Assert.All(p.Neighbours, n =>
            {
                Assert.NotEqual(p.Id, n);
                Assert.Contains(n, provinceIds);
                Assert.Contains(p.Id, s.Provinces[n.Value - 1].Neighbours);
            });
            Assert.All(p.Settlements, id => Assert.Equal(p.Id, s.Settlements[id.Value - 1].Province));
            Assert.Equal(p.Population, p.Settlements.Sum(id => s.Settlements[id.Value - 1].Population));
            Assert.All(p.Deposits, d => Assert.True(s.Goods[d.Good.Value - 1].IsRaw));
            Assert.Equal(p.CellCount, s.Map.CellProvince.Count(c => c == p.Id.Value));
        });
        Assert.All(s.Settlements, st => Assert.Equal(st.Province.Value, s.Map.CellProvince[st.Y * s.Map.Width + st.X]));
        Assert.All(s.Map.CellProvince, c => Assert.Contains(new ProvinceId(c), provinceIds));
        Assert.Equal(s.Provinces.Length, s.Provinces.Select(p => p.Id.Value).Distinct().Count());
    }

    [Fact]
    public void SameOptions_GiveEqualWorldsAndDifferentSeedsDoNot()
    {
        WorldSnapshot a = NewHost(5).Server.World;
        WorldSnapshot b = NewHost(5).Server.World;
        WorldSnapshot c = NewHost(6).Server.World;
        Assert.Equal(a.StateHash, b.StateHash);
        Assert.Equal(a.Map.CellProvince.ToArray(), b.Map.CellProvince.ToArray());
        Assert.Equal(a.Provinces.Select(p => p.Name), b.Provinces.Select(p => p.Name));
        Assert.NotEqual(a.StateHash, c.StateHash);
    }

    [Fact]
    public void Advance_KeepsTheWorldAndMovesTheClock()
    {
        SimHost host = NewHost();
        WorldSnapshot before = host.Server.World;
        host.Advance(45);
        WorldSnapshot after = host.Server.World;
        Assert.Equal(45, after.Tick);
        Assert.Equal((1L, 2, 16), (after.Year, after.Month, after.Day));
        Assert.Equal(before.Map.CellProvince.ToArray(), after.Map.CellProvince.ToArray());
        Assert.Equal(before.Provinces.Select(p => p.Owner), after.Provinces.Select(p => p.Owner));
        Assert.NotEqual(before.StateHash, after.StateHash);
        Assert.NotEqual(before.Countries[0].TreasuryMilli, after.Countries[0].TreasuryMilli);
    }

    [Fact]
    public void Commands_StillGoThroughValidationInTheLargerWorld()
    {
        SimHost host = NewHost();
        long ok = host.Submit(new SetTaxRate(P1, new CountryId(1), 2000));
        long denied = host.Submit(new SetTaxRate(P1, new CountryId(2), 2000));
        host.Advance(1);
        CommandResult[] results = host.DrainResults().OrderBy(r => r.RequestId).ToArray();
        Assert.Equal(new[] { ok, denied }, results.Select(r => r.RequestId));
        Assert.True(results[0].Accepted);
        Assert.Equal(Reject.NotAuthorized, results[1].Reason);
        Assert.Equal(2000, host.Server.World.Countries[0].TaxBasisPoints);
    }

    [Fact]
    public void ReplayingTheCommandLog_ReproducesTheHashInTheLargerWorld()
    {
        SimHost live = NewHost(9);
        live.Advance(10);
        live.Submit(new SetTaxRate(P1, new CountryId(1), 3000));
        live.Advance(40);

        SimHost replay = NewHost(9);
        long tick = 0;
        foreach (LoggedCommand logged in live.CommandLog)
        {
            if (logged.Tick > tick) replay.Advance((int)(logged.Tick - tick));
            tick = logged.Tick;
            replay.Replay(logged);
        }
        replay.Advance((int)(live.Tick - tick));
        Assert.Equal(live.Server.World.StateHash, replay.Server.World.StateHash);
    }
}
