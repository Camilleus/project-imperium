using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Sim;
using Imperium.Sim.World;

namespace Imperium.Host;

/// <summary>A command that was applied, with the tick whose Input phase applied it. Replaying the log on a fresh host reproduces the state hash.</summary>
public readonly record struct LoggedCommand(long Tick, long RequestId, Command Command);

/// <summary>
/// In-process authoritative host (ADR-0015): validates commands, applies them at the Input phase in request order,
/// and publishes immutable snapshots. Synchronous and single-threaded.
/// </summary>
public sealed class SimHost : ISimHost
{
    private readonly Simulation _sim;
    private readonly List<Pending> _queue = new();
    private readonly List<CommandResult> _results = new();
    private readonly List<LoggedCommand> _log = new();
    private readonly WorldStatics _statics;
    private long _nextRequestId = 1;

    public SimHost(NewWorldOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ImmutableArray<int> players = options.Players.IsDefault
            ? ImmutableArray<int>.Empty
            : options.Players.Select(p => p.Value).ToImmutableArray();
        _sim = Simulation.Create(new WorldParams(options.Seed, options.CountryCount, players));
        _statics = WorldStatics.From(_sim.World());
        Snapshot = BuildSnapshot();
    }

    public long Tick => _sim.Tick;

    public WorldSnapshot Snapshot { get; private set; }

    public IReadOnlyList<LoggedCommand> CommandLog => _log;

    public long Submit(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        long requestId = _nextRequestId++;
        SimCommand? translated = Translate(command);
        Reject reason = translated is null ? Reject.UnsupportedCommand : Map(_sim.Validate(translated));
        if (reason != Reject.None)
        {
            _results.Add(new CommandResult(requestId, reason, _sim.Tick));
            return requestId;
        }
        _queue.Add(new Pending(requestId, command, translated!));
        return requestId;
    }

    public void Advance(int ticks)
    {
        if (ticks < 1) throw new ArgumentOutOfRangeException(nameof(ticks));
        for (int i = 0; i < ticks; i++)
        {
            Pending[] batch = _queue.ToArray();
            _queue.Clear();
            long tick = _sim.Tick;
            SimReject[] outcomes = _sim.RunTick(Array.ConvertAll(batch, p => p.Translated));
            for (int c = 0; c < batch.Length; c++)
            {
                Reject reason = Map(outcomes[c]);
                _results.Add(new CommandResult(batch[c].RequestId, reason, tick));
                if (reason == Reject.None) _log.Add(new LoggedCommand(tick, batch[c].RequestId, batch[c].Command));
            }
        }
        Snapshot = BuildSnapshot();
    }

    public IReadOnlyList<CommandResult> DrainResults()
    {
        CommandResult[] drained = _results.ToArray();
        _results.Clear();
        return drained;
    }

    private static SimCommand? Translate(Command command) => command switch
    {
        SetTaxRate set => new SetTaxRateCommand(set.Issuer.Value, set.Country.Value, set.BasisPoints),
        _ => null,
    };

    private static Reject Map(SimReject reject) => reject switch
    {
        SimReject.None => Reject.None,
        SimReject.NotController => Reject.NotController,
        SimReject.UnknownTarget => Reject.UnknownTarget,
        SimReject.OutOfRange => Reject.OutOfRange,
        _ => Reject.UnsupportedCommand,
    };

    private WorldSnapshot BuildSnapshot()
    {
        ImmutableArray<CountryView> countries = _sim.Countries()
            .Select(c => new CountryView(new CountryId(c.Id), c.Name, c.Controller == 0 ? null : new PlayerId(c.Controller), c.Treasury.Milli, c.TaxBasisPoints))
            .ToImmutableArray();
        Imperium.Core.Time.GameDate date = _sim.Date;
        return new WorldSnapshot(_sim.Tick, date.Year, date.Month, date.Day, _sim.Seed, _sim.StateHash(), countries, _statics.Map, _statics.Goods, _statics.Provinces, _statics.Settlements);
    }

    /// <summary>The generated world never changes in M1.B, so its views are translated once and shared by every snapshot.</summary>
    private sealed record WorldStatics(MapView Map, ImmutableArray<GoodView> Goods, ImmutableArray<ProvinceView> Provinces, ImmutableArray<SettlementView> Settlements)
    {
        public static WorldStatics From(WorldInfo world) => new(
            new MapView(world.Map.Width, world.Map.Height, world.Map.CellProvince),
            world.Goods.Select(g => new GoodView(new GoodId(g.Id), g.Key, g.Name, g.IsRaw)).ToImmutableArray(),
            world.Provinces.Select(p => new ProvinceView(
                new ProvinceId(p.Id), p.Name, new CountryId(p.Owner), p.Terrain, p.Coastal, p.HasRiver, p.CenterX, p.CenterY, p.CellCount, p.Population,
                p.Neighbours.Select(n => new ProvinceId(n)).ToImmutableArray(),
                p.Settlements.Select(n => new SettlementId(n)).ToImmutableArray(),
                p.Deposits.Select(d => new DepositView(new GoodId(d.GoodId), d.Richness)).ToImmutableArray())).ToImmutableArray(),
            world.Settlements.Select(s => new SettlementView(new SettlementId(s.Id), s.Name, new ProvinceId(s.Province), s.Kind, s.Population, s.X, s.Y)).ToImmutableArray());
    }

    private readonly record struct Pending(long RequestId, Command Command, SimCommand Translated);
}
