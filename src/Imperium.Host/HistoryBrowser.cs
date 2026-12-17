using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Api;
using Imperium.Core.Time;
using Imperium.Sim;
using Imperium.Sim.History;

namespace Imperium.Host;

/// <summary>
/// <see cref="IHistoryBrowser"/> over the simulation's history register. Holds a derived, read-only territorial timeline; it reads the register and
/// the controller grants and writes nothing to the simulation.
/// </summary>
public sealed class HistoryBrowser : IHistoryBrowser
{
    private readonly Simulation _sim;
    private readonly TerritorialTimeline _territory;

    internal HistoryBrowser(Simulation sim)
    {
        _sim = sim;
        ImmutableArray<int>.Builder owners = ImmutableArray.CreateBuilder<int>(sim.World().Provinces.Length);
        foreach (Imperium.Sim.World.ProvinceInfo p in sim.World().Provinces) owners.Add(p.Owner);
        _territory = new TerritorialTimeline(owners.MoveToImmutable());
    }

    public long Horizon => _sim.Tick;

    internal TerritorialTimeline Territory
    {
        get
        {
            _territory.Sync(_sim.History);
            return _territory;
        }
    }

    public HistoryPage Events(ControllerId viewer, HistoryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Func<HistoryEvent, bool> visible = Visibility(viewer);
        HistoryQuery query = ToQuery(filter);
        int total = _sim.History.CountMatching(query, visible);
        ImmutableArray<HistoryEvent> events = _sim.History.Query(query, visible);
        return new HistoryPage(Horizon, total, events.IsEmpty ? ImmutableArray<HistoryEventView>.Empty : ToViews(events));
    }

    public HistoryEventView? Event(ControllerId viewer, long id)
    {
        HistoryEvent? e = _sim.History.Find(id);
        return e is not null && Visibility(viewer)(e) ? ToView(e) : null;
    }

    public PoliticalMapView PoliticalMapAt(ControllerId viewer, long tick)
    {
        RequireViewer(viewer);
        if (tick < 0 || tick > Horizon) throw new ArgumentOutOfRangeException(nameof(tick), "History can be browsed from tick 0 to the current tick");
        ImmutableArray<ProvinceStatus> state = Territory.StateAt(tick);
        ImmutableArray<ProvinceHoldingView>.Builder holdings = ImmutableArray.CreateBuilder<ProvinceHoldingView>(state.Length);
        for (int i = 0; i < state.Length; i++) holdings.Add(Holding(i + 1, state[i]));
        return new PoliticalMapView(tick, holdings.MoveToImmutable());
    }

    public ProvinceHistoryView ProvinceHistory(ControllerId viewer, ProvinceId province)
    {
        RequireViewer(viewer);
        TerritorialTimeline territory = Territory;
        if (province.Value < 1 || province.Value > territory.ProvinceCount) throw new ArgumentOutOfRangeException(nameof(province));
        ProvinceStatus genesis = territory.StatusAt(province.Value, 0);
        ImmutableArray<ProvinceChangeView>.Builder changes = ImmutableArray.CreateBuilder<ProvinceChangeView>();
        foreach (ProvinceChange c in territory.ChangesOf(province.Value))
        {
            GameDate date = DateOf(c.Tick);
            changes.Add(new ProvinceChangeView(c.Tick, date.Year, date.Month, date.Day, c.EventId, (HistoryEventKind)(int)c.Type, Holding(province.Value, c.Before), Holding(province.Value, c.After)));
        }
        return new ProvinceHistoryView(Holding(province.Value, genesis), changes.ToImmutable());
    }

    public ImmutableArray<HistoryBucketView> Buckets(ControllerId viewer, HistoryFilter filter, long bucketTicks)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (bucketTicks < 1) throw new ArgumentOutOfRangeException(nameof(bucketTicks));
        ImmutableArray<HistoryEvent> events = _sim.History.Query(ToQuery(filter) with { Skip = 0, Limit = int.MaxValue }, Visibility(viewer));
        ImmutableArray<HistoryBucketView>.Builder buckets = ImmutableArray.CreateBuilder<HistoryBucketView>();
        long start = -1;
        int count = 0;
        HistoryImportance top = HistoryImportance.Minor;
        long first = 0;
        foreach (HistoryEvent e in events)
        {
            long bucket = e.Tick / bucketTicks * bucketTicks;
            if (bucket != start && count > 0)
            {
                buckets.Add(new HistoryBucketView(start, count, (HistoryImportanceLevel)(int)top, first));
                count = 0;
                top = HistoryImportance.Minor;
            }
            if (count == 0)
            {
                start = bucket;
                first = e.Id;
            }
            count++;
            if (e.Importance > top) top = e.Importance;
        }
        if (count > 0) buckets.Add(new HistoryBucketView(start, count, (HistoryImportanceLevel)(int)top, first));
        return buckets.ToImmutable();
    }

    private void RequireViewer(ControllerId viewer)
    {
        foreach (ControllerInfo c in _sim.Controllers())
        {
            if (c.Id == viewer.Value) return;
        }
        throw new ArgumentException("Viewer is not a registered controller", nameof(viewer));
    }

    private Func<HistoryEvent, bool> Visibility(ControllerId viewer)
    {
        RequireViewer(viewer);
        foreach (ControllerInfo c in _sim.Controllers())
        {
            if (c.Id == viewer.Value && c.Kind == Imperium.Sim.ControllerKind.Observer) return _ => true;
        }
        var own = new HashSet<int>();
        foreach (GrantInfo g in _sim.Grants())
        {
            if (g.Controller == viewer.Value && (g.Permissions & Permissions.Sovereign) != 0) own.Add(g.CountryId);
        }
        return e => HistoryCatalog.Of(e.Type).Visibility == HistoryVisibility.Public || own.Contains(e.PrimaryCountryId);
    }

    private static HistoryQuery ToQuery(HistoryFilter f) => new()
    {
        FromTick = f.FromTick,
        ToTick = f.ToTick,
        Categories = (HistoryCategory)(int)f.Categories,
        CountryId = f.Country.Value,
        ProvinceId = f.Province.Value,
        RulerId = f.Ruler,
        MinImportance = (HistoryImportance)(int)f.MinImportance,
        Skip = f.Skip,
        Limit = f.Limit,
    };

    private static GameDate DateOf(long tick) => GameDate.From(1, 1, 1).AddDays(tick);

    private static ProvinceHoldingView Holding(int province, ProvinceStatus s) => new(new ProvinceId(province), new CountryId(s.Owner), new CountryId(s.Controller), s.Integrated);

    private static ImmutableArray<HistoryEventView> ToViews(ImmutableArray<HistoryEvent> events)
    {
        ImmutableArray<HistoryEventView>.Builder views = ImmutableArray.CreateBuilder<HistoryEventView>(events.Length);
        foreach (HistoryEvent e in events) views.Add(ToView(e));
        return views.MoveToImmutable();
    }

    private static HistoryEventView ToView(HistoryEvent e)
    {
        GameDate date = DateOf(e.Tick);
        ImmutableArray<CountryId>.Builder secondary = ImmutableArray.CreateBuilder<CountryId>(e.SecondaryCountryIds.Length);
        foreach (int c in e.SecondaryCountryIds) secondary.Add(new CountryId(c));
        ImmutableArray<ProvinceId>.Builder provinces = ImmutableArray.CreateBuilder<ProvinceId>(e.ProvinceIds.Length);
        foreach (int p in e.ProvinceIds) provinces.Add(new ProvinceId(p));
        ImmutableArray<HistoryFieldView>.Builder data = ImmutableArray.CreateBuilder<HistoryFieldView>(e.Data.Length);
        foreach (HistoryField f in e.Data) data.Add(new HistoryFieldView(f.Key, f.Value));
        return new HistoryEventView(
            e.Id,
            e.Tick,
            date.Year,
            date.Month,
            date.Day,
            (HistoryEventKind)(int)e.Type,
            (HistoryCategories)(int)HistoryCatalog.Of(e.Type).Category,
            (HistoryImportanceLevel)(int)e.Importance,
            new CountryId(e.PrimaryCountryId),
            secondary.MoveToImmutable(),
            provinces.MoveToImmutable(),
            e.RulerIds,
            e.RelatedWarId,
            e.CauseEventId,
            data.MoveToImmutable(),
            e.SchemaVersion);
    }
}
