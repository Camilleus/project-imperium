using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace Imperium.Sim.History;

/// <summary>
/// Who holds a province. Three different facts, never conflated: <see cref="Owner"/> is the formal owner, <see cref="Controller"/> is whoever
/// holds it militarily (an occupier differs from the owner), and <see cref="Integrated"/> says the owner has administratively absorbed it.
/// </summary>
public readonly record struct ProvinceStatus(int Owner, int Controller, bool Integrated)
{
    public bool Occupied => Owner != Controller;
}

/// <summary>One change to one province, as it appears in that province's history.</summary>
public readonly record struct ProvinceChange(long Tick, long EventId, HistoryEventType Type, ProvinceStatus Before, ProvinceStatus After);

/// <summary>
/// Read-only projection of province holdings over time: genesis holdings plus the territorial events of a <see cref="HistoryArchive"/>.
/// It never touches simulation state. Periodic checkpoints bound the cost of a lookup to one checkpoint copy plus at most
/// <see cref="CheckpointInterval"/> event applications, whatever the length of the game. The cache is derived and never hashed or saved.
/// </summary>
/// <remarks>"State at tick T" is the state a snapshot with <c>Tick == T</c> shows: it includes every event whose tick is strictly less than T.</remarks>
public sealed class TerritorialTimeline
{
    public const int DefaultCheckpointInterval = 1024;

    private readonly ImmutableArray<ProvinceStatus> _genesis;
    private readonly int _interval;
    private readonly List<HistoryEvent> _events = new();
    private readonly List<Checkpoint> _checkpoints = new();
    private readonly ProvinceStatus[] _live;
    private int _synced;

    public TerritorialTimeline(ImmutableArray<int> genesisOwners, int checkpointInterval = DefaultCheckpointInterval)
    {
        if (genesisOwners.IsDefault) throw new ArgumentException("Genesis owners must be set", nameof(genesisOwners));
        if (checkpointInterval < 1) throw new ArgumentOutOfRangeException(nameof(checkpointInterval));
        _interval = checkpointInterval;
        ImmutableArray<ProvinceStatus>.Builder genesis = ImmutableArray.CreateBuilder<ProvinceStatus>(genesisOwners.Length);
        foreach (int owner in genesisOwners) genesis.Add(new ProvinceStatus(owner, owner, true));
        _genesis = genesis.MoveToImmutable();
        _live = new ProvinceStatus[_genesis.Length];
        _genesis.CopyTo(_live);
    }

    public int ProvinceCount => _genesis.Length;

    public int CheckpointInterval => _interval;

    public int CheckpointCount => _checkpoints.Count;

    public int TerritorialEventCount => _events.Count;

    public static bool IsTerritorial(HistoryEventType type) => HistoryCatalog.Of(type).Category == HistoryCategory.Territory;

    /// <summary>Consumes events appended to <paramref name="archive"/> since the last call. Cheap when nothing is new.</summary>
    public void Sync(HistoryArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        if (archive.Count < _synced) throw new InvalidOperationException("The archive shrank; a timeline cannot follow a different history");
        for (; _synced < archive.Count; _synced++)
        {
            HistoryEvent e = archive[_synced];
            if (!IsTerritorial(e.Type)) continue;
            Apply(_live, e);
            _events.Add(e);
            if (_events.Count % _interval == 0) _checkpoints.Add(new Checkpoint(_events.Count, (ProvinceStatus[])_live.Clone()));
        }
    }

    /// <summary>Holdings of every province (index = province id - 1) as a snapshot taken at <paramref name="tick"/> shows them.</summary>
    public ImmutableArray<ProvinceStatus> StateAt(long tick)
    {
        int applied = CountBefore(tick);
        int cp = _checkpoints.Count == 0 ? -1 : FindCheckpoint(applied);
        var state = new ProvinceStatus[_genesis.Length];
        int from;
        if (cp >= 0)
        {
            Array.Copy(_checkpoints[cp].State, state, state.Length);
            from = _checkpoints[cp].Applied;
        }
        else
        {
            _genesis.CopyTo(state);
            from = 0;
        }
        for (int i = from; i < applied; i++) Apply(state, _events[i]);
        return System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(state);
    }

    /// <summary>The province's holdings at <paramref name="tick"/>.</summary>
    public ProvinceStatus StatusAt(int province, long tick)
    {
        CheckProvince(province);
        ProvinceStatus status = _genesis[province - 1];
        foreach (ProvinceChange change in ChangesOf(province))
        {
            if (change.Tick >= tick) break;
            status = change.After;
        }
        return status;
    }

    /// <summary>Every change to one province from genesis to now, in order. Scans only that province's events.</summary>
    public ImmutableArray<ProvinceChange> ChangesOf(int province)
    {
        CheckProvince(province);
        ImmutableArray<ProvinceChange>.Builder changes = ImmutableArray.CreateBuilder<ProvinceChange>();
        ProvinceStatus status = _genesis[province - 1];
        foreach (HistoryEvent e in _events)
        {
            if (!e.ProvinceIds.Contains(province)) continue;
            ProvinceStatus after = Next(status, e);
            changes.Add(new ProvinceChange(e.Tick, e.Id, e.Type, status, after));
            status = after;
        }
        return changes.ToImmutable();
    }

    private void CheckProvince(int province)
    {
        if (province < 1 || province > _genesis.Length) throw new ArgumentOutOfRangeException(nameof(province));
    }

    private int CountBefore(long tick)
    {
        int lo = 0;
        int hi = _events.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (_events[mid].Tick < tick) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private int FindCheckpoint(int applied)
    {
        int lo = 0;
        int hi = _checkpoints.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (_checkpoints[mid].Applied <= applied) lo = mid + 1;
            else hi = mid;
        }
        return lo - 1;
    }

    private static void Apply(ProvinceStatus[] state, HistoryEvent e)
    {
        foreach (int province in e.ProvinceIds)
        {
            if (province < 1 || province > state.Length) throw new InvalidOperationException($"Event {e.Id} names unknown province {province}");
            state[province - 1] = Next(state[province - 1], e);
        }
    }

    private static ProvinceStatus Next(ProvinceStatus s, HistoryEvent e) => e.Type switch
    {
        HistoryEventType.ProvinceOccupied => s with { Controller = e.PrimaryCountryId },
        HistoryEventType.ProvinceLiberated => s with { Controller = s.Owner },
        HistoryEventType.ProvinceTransferred => new ProvinceStatus(e.PrimaryCountryId, e.PrimaryCountryId, false),
        HistoryEventType.ProvinceIntegrated => s with { Integrated = true },
        _ => s,
    };

    private sealed record Checkpoint(int Applied, ProvinceStatus[] State);
}
