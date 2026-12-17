using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

public class EconomyViewTests
{
    private static readonly ControllerId P1 = new(1);
    private static readonly ControllerId P2 = new(2);

    private static SimHost NewHost(ulong seed = 42) => new(new NewWorldOptions(seed, 4, ImmutableArray.Create(P1, P2)));

    private static string Flatten(EconomyView view) => string.Join("|", view.Countries.Select(c =>
        $"{c.Country.Value},{c.Population},{c.Employed},{c.HouseholdCashMilli},{c.CompanyCashMilli},{c.TreasuryMilli},{c.NeedSatisfactionPermille},{c.LastTick}"
        + string.Concat(c.Cohorts.Select(k => k.ToString())) + string.Concat(c.Goods.Select(g => g.ToString()))));

    [Fact]
    public void ViewerSeesOnlyTheEconomyOfCountriesItControls()
    {
        SimHost host = NewHost();
        host.Advance(5);
        EconomyView own = host.SnapshotFor(P1).Economy!;
        Assert.Equal(new[] { 1 }, own.Countries.Select(c => c.Country.Value));
        EconomyView other = host.SnapshotFor(P2).Economy!;
        Assert.Equal(new[] { 2 }, other.Countries.Select(c => c.Country.Value));
        Assert.Equal(new[] { 1, 2, 3, 4 }, host.Server.World.Economy!.Countries.Select(c => c.Country.Value));
    }

    [Fact]
    public void EconomyViewReportsPopulationEmploymentMarketsAndFlows()
    {
        SimHost host = NewHost();
        host.Advance(10);
        CountryEconomyView view = host.SnapshotFor(P1).Economy!.Countries.Single();
        Assert.Equal(3, view.Cohorts.Length);
        Assert.Equal(view.Population, view.Cohorts.Sum(c => c.Population));
        Assert.Equal(view.Employed, view.Cohorts.Sum(c => c.Employed));
        Assert.InRange(view.Employed, 1, view.Workforce);
        Assert.Equal(12, view.Goods.Length);
        Assert.All(view.Goods, good => Assert.True(good.PriceMilli > 0));
        Assert.True(view.LastTick.WagesMilli > 0);
        Assert.True(view.HouseholdCashMilli > 0);
        Assert.InRange(view.NeedSatisfactionPermille, 0, 1000);
    }

    [Fact]
    public void EconomyViewDoesNotChangeTheStateHashAndIsDeterministic()
    {
        SimHost a = NewHost(7);
        SimHost b = NewHost(7);
        a.Advance(60);
        _ = a.SnapshotFor(P1);
        b.Advance(60);
        Assert.Equal(a.Server.World.StateHash, b.Server.World.StateHash);
        Assert.Equal(Flatten(a.Server.World.Economy!), Flatten(b.Server.World.Economy!));
    }

    [Fact]
    public void PublicSpendingCommandIsAuthorizedLikeTaxAndVisibleInTheSnapshot()
    {
        SimHost host = NewHost();
        long ok = host.Submit(new SetPublicSpending(P1, new CountryId(1), 250));
        long denied = host.Submit(new SetPublicSpending(P1, new CountryId(2), 250));
        long range = host.Submit(new SetPublicSpending(P1, new CountryId(1), 1001));
        host.Advance(1);
        var results = host.DrainResults().ToDictionary(r => r.RequestId, r => r.Reason);
        Assert.Equal(Reject.None, results[ok]);
        Assert.Equal(Reject.NotAuthorized, results[denied]);
        Assert.Equal(Reject.OutOfRange, results[range]);
        Assert.Equal(250, host.SnapshotFor(P1).Countries[0].PublicSpendingPermille);
        Assert.Contains(host.CommandLog, e => e.Command is SetPublicSpending);
    }

    [Fact]
    public void ReplayingTheCommandLogReproducesTheEconomy()
    {
        SimHost live = NewHost(3);
        live.Submit(new SetTaxRate(P1, new CountryId(1), 2500));
        live.Submit(new SetPublicSpending(P1, new CountryId(1), 400));
        live.Advance(90);
        SimHost replay = NewHost(3);
        foreach (LoggedCommand entry in live.CommandLog)
        {
            if (replay.Tick < entry.Tick) replay.Advance((int)(entry.Tick - replay.Tick));
            replay.Replay(entry);
        }
        replay.Advance((int)(live.Tick - replay.Tick));
        Assert.Equal(live.Server.World.StateHash, replay.Server.World.StateHash);
    }
}
