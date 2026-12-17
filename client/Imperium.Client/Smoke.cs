using System.Collections.Immutable;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client;

/// <summary>Headless contract smoke: the Godot-hosted simulation must be bit-identical to the headless runner and expose the M1.B world.</summary>
public static class Smoke
{
    public static int Run()
    {
        var player = new ControllerId(1);
        ISimHost host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(player)));
        host.Submit(new SetTaxRate(player, new CountryId(1), 2500));
        host.Advance(30);

        WorldSnapshot s = host.SnapshotFor(player);
        var geometry = new MapGeometry(s.Map, p => s.Provinces[p - 1].Owner.Value);
        bool selectable = true;
        foreach (ProvinceView p in s.Provinces) selectable &= geometry.ProvinceAt(p.CenterX, p.CenterY) == p.Id.Value;

        bool world = s.Countries.Length == 4 && s.Provinces.Length == 24 && s.Settlements.Length == 14 && s.Goods.Length == 12 && selectable;
        HistoryPage history = host.History.Events(player, new HistoryFilter { Limit = 100 });
        PoliticalMapView past = host.History.PoliticalMapAt(player, 15);
        bool historyOk = history.Total == 5 && history.Events[^1].Kind == HistoryEventKind.TaxRateChanged && past.Tick == 15 && past.Provinces.Length == s.Provinces.Length && host.History.Horizon == 30;
        bool ok = historyOk && s.Tick == 30 && s.Countries[0].TaxBasisPoints == 2500 && world;
        GD.Print($"IMPERIUM_SMOKE {(ok ? "OK" : "FAIL")} tick={s.Tick} date={s.Year}-{s.Month:D2}-{s.Day:D2} hash={s.StateHash:x16} runtime={System.Environment.Version} provinces={s.Provinces.Length} settlements={s.Settlements.Length} goods={s.Goods.Length} selectable={selectable} history={history.Total}");
        return ok ? 0 : 1;
    }
}
