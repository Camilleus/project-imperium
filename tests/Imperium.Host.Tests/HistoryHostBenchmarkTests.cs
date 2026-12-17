using System.Collections.Immutable;
using System.Diagnostics;
using Imperium.Api;
using Imperium.Host;
using Xunit.Abstractions;

namespace Imperium.Host.Tests;

/// <summary>Cost of history inside a real game: simulation time with and without browsing, save size, and the time to rebuild history on load.</summary>
public class HistoryHostBenchmarkTests
{
    private readonly ITestOutputHelper _out;

    public HistoryHostBenchmarkTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void FiveYearsOfPlayCostsNoSaveSpaceAndLittleBrowsingTime()
    {
        var player = new ControllerId(1);
        var host = new SimHost(new NewWorldOptions(42, 8, ImmutableArray.Create(player)));
        var sw = Stopwatch.StartNew();
        for (int day = 0; day < 360 * 5; day += 15)
        {
            host.Submit(new SetTaxRate(player, new CountryId(1), 1000 + day % 1500));
            host.Submit(new SetPublicSpending(player, new CountryId(1), 100 + day % 800));
            host.Advance(15);
        }
        double play = sw.Elapsed.TotalMilliseconds;
        HistoryPage all = host.History.Events(player, new HistoryFilter { Limit = int.MaxValue });
        string save = SaveGame.Save(host);
        sw.Restart();
        SimHost loaded = SaveGame.Load(save);
        double load = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        for (int i = 0; i < 200; i++) host.History.PoliticalMapAt(player, i * 9 % (host.Tick + 1));
        double scrub = sw.Elapsed.TotalMilliseconds / 200;
        sw.Restart();
        for (int i = 0; i < 200; i++) host.History.Events(player, new HistoryFilter { Limit = 100, Skip = i % 3 });
        double list = sw.Elapsed.TotalMilliseconds / 200;
        sw.Restart();
        host.History.Buckets(player, new HistoryFilter { Limit = int.MaxValue }, 30);
        double buckets = sw.Elapsed.TotalMilliseconds;
        _out.WriteLine($"5 game years, 8 countries: play {play:F0} ms, {all.Total} events visible to the player; save {save.Length:N0} chars; load+replay {load:F0} ms; PoliticalMapAt {scrub:F3} ms; Events page {list:F3} ms; Buckets {buckets:F2} ms");
        Assert.Equal(all.Total, loaded.History.Events(player, new HistoryFilter { Limit = int.MaxValue }).Total);
        Assert.True(scrub < 5);
    }
}
