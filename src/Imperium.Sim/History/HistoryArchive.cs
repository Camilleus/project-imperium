using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Hashing;

namespace Imperium.Sim.History;

/// <summary>Filter for <see cref="HistoryArchive.Query"/>. A zero id means "any". Ticks are inclusive.</summary>
public sealed record HistoryQuery
{
    public long FromTick { get; init; }

    public long ToTick { get; init; } = long.MaxValue;

    public HistoryCategory Categories { get; init; } = HistoryCategory.All;

    /// <summary>Matches events whose primary or secondary country is this one.</summary>
    public int CountryId { get; init; }

    public int ProvinceId { get; init; }

    public int RulerId { get; init; }

    public HistoryImportance MinImportance { get; init; }

    public int Skip { get; init; }

    public int Limit { get; init; } = 200;
}

/// <summary>
/// The append-only register of historical events: the single source of truth for chronicles, biographies, province histories and the atlas.
/// Only the simulation appends (<see cref="Append"/> is internal); everything else reads. The indexes are derived and rebuilt with the events.
/// </summary>
public sealed class HistoryArchive
{
    private readonly List<HistoryEvent> _events = new();
    private readonly Dictionary<int, List<int>> _byCountry = new();
    private readonly Dictionary<int, List<int>> _byProvince = new();
    private readonly Dictionary<int, List<int>> _byRuler = new();

    public int Count => _events.Count;

    public HistoryEvent this[int index] => _events[index];

    /// <summary>The event with this id, or null. Ids are dense and start at 1, so this is a direct lookup.</summary>
    public HistoryEvent? Find(long id) => id >= 1 && id <= _events.Count ? _events[(int)(id - 1)] : null;

    internal HistoryEvent Append(
        long tick,
        HistoryEventType type,
        int primaryCountry,
        ImmutableArray<int> secondary = default,
        ImmutableArray<int> provinces = default,
        ImmutableArray<int> rulers = default,
        long war = 0,
        long cause = 0,
        ImmutableArray<HistoryField> data = default,
        HistoryImportance? importance = null)
    {
        if (_events.Count > 0 && tick < _events[^1].Tick) throw new InvalidOperationException("History events must be appended in tick order");
        HistoryCatalog.Entry entry = HistoryCatalog.Of(type);
        var e = new HistoryEvent(
            _events.Count + 1,
            tick,
            type,
            importance ?? entry.Importance,
            primaryCountry,
            secondary.IsDefault ? ImmutableArray<int>.Empty : secondary,
            provinces.IsDefault ? ImmutableArray<int>.Empty : provinces,
            rulers.IsDefault ? ImmutableArray<int>.Empty : rulers,
            war,
            cause,
            data.IsDefault ? ImmutableArray<HistoryField>.Empty : data,
            entry.SchemaVersion);
        int index = _events.Count;
        _events.Add(e);
        Index(_byCountry, e.PrimaryCountryId, index);
        foreach (int c in e.SecondaryCountryIds) Index(_byCountry, c, index);
        foreach (int p in e.ProvinceIds) Index(_byProvince, p, index);
        foreach (int r in e.RulerIds) Index(_byRuler, r, index);
        return e;
    }

    /// <summary>Events in publication order. Two calls with the same filter return the same list as long as no event was appended in range.</summary>
    public ImmutableArray<HistoryEvent> Query(HistoryQuery query, Func<HistoryEvent, bool>? visible = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Limit < 0 || query.Skip < 0) throw new ArgumentOutOfRangeException(nameof(query));
        ImmutableArray<HistoryEvent>.Builder result = ImmutableArray.CreateBuilder<HistoryEvent>();
        if (query.Limit == 0) return result.ToImmutable();
        int skipped = 0;
        List<int>? candidates = query.ProvinceId != 0 ? Lookup(_byProvince, query.ProvinceId)
            : query.RulerId != 0 ? Lookup(_byRuler, query.RulerId)
            : query.CountryId != 0 ? Lookup(_byCountry, query.CountryId)
            : null;
        if (candidates is not null && candidates.Count == 0) return result.ToImmutable();
        int count = candidates?.Count ?? _events.Count;
        int start = LowerBound(candidates, count, query.FromTick);
        for (int i = start; i < count; i++)
        {
            HistoryEvent e = _events[candidates is null ? i : candidates[i]];
            if (e.Tick > query.ToTick) break;
            if (!Matches(e, query) || (visible is not null && !visible(e))) continue;
            if (skipped < query.Skip)
            {
                skipped++;
                continue;
            }
            result.Add(e);
            if (result.Count >= query.Limit) break;
        }
        return result.ToImmutable();
    }

    /// <summary>Number of events matching the filter (ignoring Skip and Limit). Used by the timeline for marker density.</summary>
    public int CountMatching(HistoryQuery query, Func<HistoryEvent, bool>? visible = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Query(query with { Skip = 0, Limit = int.MaxValue }, visible).Length;
    }

    internal void AddTo(ref StateHasher hasher)
    {
        hasher.Add(_events.Count);
        foreach (HistoryEvent e in _events) e.AddTo(ref hasher);
    }

    private static bool Matches(HistoryEvent e, HistoryQuery q)
    {
        if ((HistoryCatalog.Of(e.Type).Category & q.Categories) == 0) return false;
        if (e.Importance < q.MinImportance) return false;
        if (q.CountryId != 0 && e.PrimaryCountryId != q.CountryId && !e.SecondaryCountryIds.Contains(q.CountryId)) return false;
        if (q.ProvinceId != 0 && !e.ProvinceIds.Contains(q.ProvinceId)) return false;
        if (q.RulerId != 0 && !e.RulerIds.Contains(q.RulerId)) return false;
        return true;
    }

    private int LowerBound(List<int>? candidates, int count, long tick)
    {
        int lo = 0;
        int hi = count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            long t = _events[candidates is null ? mid : candidates[mid]].Tick;
            if (t < tick) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private static void Index(Dictionary<int, List<int>> map, int key, int index)
    {
        if (key == 0) return;
        if (!map.TryGetValue(key, out List<int>? list)) map[key] = list = new List<int>();
        if (list.Count == 0 || list[^1] != index) list.Add(index);
    }

    private static List<int> Lookup(Dictionary<int, List<int>> map, int key) => map.TryGetValue(key, out List<int>? list) ? list : new List<int>();
}
