using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Sim;
using Imperium.Sim.World;

namespace Imperium.Host;

/// <summary>A command (controller or system) that was applied, with the tick whose Input phase applied it. Replaying the log on a fresh host, in order, reproduces the state hash.</summary>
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
    private readonly HistoryBrowser _history;
    private readonly WorldIdentityView _identity;
    private long _nextRequestId = 1;

    public SimHost(NewWorldOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        ImmutableArray<int> players = options.Players.IsDefault
            ? ImmutableArray<int>.Empty
            : options.Players.Select(p => p.Value).ToImmutableArray();
        Ruleset ruleset = options.RulesetKey is null || options.RulesetKey == Ruleset.HistoricalM1.Key
            ? Ruleset.HistoricalM1
            : throw new ArgumentException($"Unknown ruleset '{options.RulesetKey}'", nameof(options));
        _sim = Simulation.Create(new WorldParams(options.Seed, options.CountryCount, players, ruleset) { Spectator = options.Spectator });
        WorldIdentity id = _sim.Identity;
        _identity = new WorldIdentityView(id.WorldKey, id.ScenarioKey, id.RulesetKey, id.RulesetVersion, id.ManifestHash);
        _statics = WorldStatics.From(_sim.World());
        _history = new HistoryBrowser(_sim);
        AiConfiguration = options.Spectator ? AI.AIConfiguration.AdaptiveTax() : AI.AIConfiguration.Off;
        Server = BuildServer();
    }

    public NewWorldOptions Options { get; }

    public long Tick => _sim.Tick;

    /// <summary>
    /// What the AI will do from the next tick on. Host-side only: it is saved with the game but is not simulation state and not in the state hash, because
    /// the decisions it produced are already in the command log. Defaults to the adaptive tax rule for spectator worlds and to off for player worlds.
    /// </summary>
    public AI.AIConfiguration AiConfiguration { get; private set; }

    public void SetAiConfiguration(AI.AIConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        AiConfiguration = configuration;
    }

    /// <summary>The Observer controller of a spectator session, or null in a player session. It holds no grants; the host refuses its commands through ordinary authorization.</summary>
    public ControllerId? ObserverController
    {
        get
        {
            foreach (ControllerInfo c in _sim.Controllers())
            {
                if (c.Kind == Imperium.Sim.ControllerKind.Observer) return new ControllerId(c.Id);
            }
            return null;
        }
    }

    /// <summary>Read-only history of this game. Browsing it never changes the simulation.</summary>
    public IHistoryBrowser History => _history;

    /// <summary>Commands accepted for the next tick but not yet applied, in request order. A save must keep them.</summary>
    public IReadOnlyList<LoggedCommand> PendingCommands => _queue.Select(p => new LoggedCommand(_sim.Tick, p.RequestId, p.Command)).ToArray();

    /// <summary>Authoritative full view. Replaced after every <see cref="Advance"/>. Host-side only: it is not exposed through <see cref="ISimHost"/>.</summary>
    public ServerSnapshot Server { get; private set; }

    public IReadOnlyList<LoggedCommand> CommandLog => _log;

    public WorldSnapshot SnapshotFor(ControllerId viewer)
    {
        if (!_sim.Controllers().Any(c => c.Id == viewer.Value)) throw new ArgumentException("Viewer is not a registered controller", nameof(viewer));
        return BuildWorld(viewer);
    }

    public long Submit(ControllerCommand command)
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

    /// <summary>
    /// Queues a system command (controller registration and control grants). Only the host calls this; <see cref="ISimHost"/> offers no way to.
    /// It is validated when applied, so a registration and a grant may share a tick.
    /// </summary>
    public long SubmitSystem(SystemCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        long requestId = _nextRequestId++;
        SimInput? translated = TranslateSystem(command);
        if (translated is null)
        {
            _results.Add(new CommandResult(requestId, Reject.UnsupportedCommand, _sim.Tick));
            return requestId;
        }
        _queue.Add(new Pending(requestId, command, translated));
        return requestId;
    }

    /// <summary>Queues a logged command again, as a replay does. The caller advances the host to <c>entry.Tick</c> first.</summary>
    public long Replay(LoggedCommand entry) => entry.Command switch
    {
        ControllerCommand c => Submit(c),
        SystemCommand s => SubmitSystem(s),
        _ => throw new ArgumentException("Unknown command kind", nameof(entry)),
    };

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
        Server = BuildServer();
    }

    public IReadOnlyList<CommandResult> DrainResults()
    {
        CommandResult[] drained = _results.ToArray();
        _results.Clear();
        return drained;
    }

    private static SimCommand? Translate(ControllerCommand command) => command switch
    {
        SetTaxRate set => new SetTaxRateCommand(set.Issuer.Value, set.Country.Value, set.BasisPoints),
        SetPublicSpending spend => new SetPublicSpendingCommand(spend.Issuer.Value, spend.Country.Value, spend.Permille),
        SetGovernmentPurchases buy => new SetGovernmentPurchasesCommand(buy.Issuer.Value, buy.Country.Value, buy.BudgetPermille, buy.GoodsMask),
        _ => null,
    };

    private static SimInput? TranslateSystem(SystemCommand command) => command switch
    {
        RegisterController reg => new RegisterControllerCommand(reg.Controller.Value, (Imperium.Sim.ControllerKind)(int)reg.Kind),
        GrantControl grant => new GrantControlCommand(grant.Controller.Value, grant.Country.Value, (Permissions)(int)grant.Permissions),
        RevokeControl revoke => new RevokeControlCommand(revoke.Controller.Value, revoke.Country.Value),
        _ => null,
    };

    private static Reject Map(SimReject reject) => reject switch
    {
        SimReject.None => Reject.None,
        SimReject.NotAuthorized => Reject.NotAuthorized,
        SimReject.UnknownController => Reject.UnknownController,
        SimReject.Conflict => Reject.Conflict,
        SimReject.UnknownTarget => Reject.UnknownTarget,
        SimReject.OutOfRange => Reject.OutOfRange,
        _ => Reject.UnsupportedCommand,
    };

    private ServerSnapshot BuildServer() => new(
        BuildWorld(null),
        _sim.Controllers().Select(c => new ControllerView(new ControllerId(c.Id), (Imperium.Api.ControllerKind)(int)c.Kind)).ToImmutableArray(),
        _sim.Grants().Select(g => new GrantView(new ControllerId(g.Controller), new CountryId(g.CountryId), (Permission)(int)g.Permissions)).ToImmutableArray());

    private WorldSnapshot BuildWorld(ControllerId? viewer)
    {
        ImmutableArray<ControllerInfo> controllers = _sim.Controllers();
        ImmutableArray<GrantInfo> grants = _sim.Grants();
        ImmutableArray<CountryView> countries = _sim.Countries()
            .Select(c => new CountryView(new CountryId(c.Id), c.Name, Relation(c.Id, viewer, controllers, grants), c.Treasury.Milli, c.TaxBasisPoints, c.PublicSpendingPermille, c.PurchaseBudgetPermille, c.PurchaseGoodsMask))
            .ToImmutableArray();
        Imperium.Core.Time.GameDate date = _sim.Date;
        (ImmutableArray<ProvinceView> provinces, ImmutableArray<SettlementView> settlements) = LivePopulation();
        return new WorldSnapshot(viewer, _sim.Tick, date.Year, date.Month, date.Day, _sim.Seed, Hash(), _identity, countries, _statics.Map, _statics.Goods, provinces, settlements)
        {
            Economy = BuildEconomy(countries, viewer),
        };
    }

    /// <summary>Settlement populations come from the cohorts; a province keeps its rural remainder and follows its settlements.</summary>
    private long _liveTick = -1;
    private (ImmutableArray<ProvinceView>, ImmutableArray<SettlementView>) _live;

    private (ImmutableArray<ProvinceView>, ImmutableArray<SettlementView>) LivePopulation()
    {
        if (_liveTick != _sim.Tick)
        {
            _live = ComputeLivePopulation();
            _liveTick = _sim.Tick;
        }
        return _live;
    }

    private (ImmutableArray<ProvinceView>, ImmutableArray<SettlementView>) ComputeLivePopulation()
    {
        var bySettlement = new Dictionary<int, long>();
        foreach (Imperium.Sim.Economy.CohortSnapshot c in EconomyNow().Cohorts) bySettlement[c.SettlementId] = bySettlement.GetValueOrDefault(c.SettlementId) + c.Population;
        ImmutableArray<SettlementView> settlements = _statics.Settlements
            .Select(s => s with { Population = (int)bySettlement.GetValueOrDefault(s.Id.Value, s.Population) }).ToImmutableArray();
        ImmutableArray<ProvinceView> provinces = _statics.Provinces.Select(p =>
        {
            int delta = 0;
            foreach (SettlementId id in p.Settlements) delta += settlements[id.Value - 1].Population - _statics.Settlements[id.Value - 1].Population;
            return p with { Population = p.Population + delta };
        }).ToImmutableArray();
        return (provinces, settlements);
    }

    private EconomyView BuildEconomy(ImmutableArray<CountryView> countries, ControllerId? viewer)
    {
        Imperium.Sim.Economy.EconomySnapshot economy = EconomyNow();
        Imperium.Sim.Economy.EconomyFlowSnapshot flows = FlowsNow();
        Imperium.Sim.Economy.EconomicRules rules = _sim.Ruleset.Economy!;
        bool observer = viewer is { } v && IsObserver(v);
        ImmutableArray<CountryEconomyView>.Builder result = ImmutableArray.CreateBuilder<CountryEconomyView>();
        foreach (CountryView country in countries)
        {
            if (viewer is not null && !observer && country.Control != ControlRelation.Self) continue;
            int id = country.Id.Value;
            var cohorts = ImmutableArray.CreateBuilder<CohortView>();
            long population = 0, employed = 0, workforce = 0, household = 0, satisfaction = 0;
            for (int kind = 0; kind < rules.CohortKinds.Length; kind++)
            {
                long kindPopulation = 0, kindEmployed = 0, kindCash = 0, kindSatisfaction = 0;
                foreach (Imperium.Sim.Economy.CohortSnapshot c in economy.Cohorts)
                {
                    if (c.CountryId != id || c.KindIndex != kind) continue;
                    kindPopulation += c.Population;
                    kindEmployed += c.Employed;
                    kindCash += c.Cash.Milli;
                    kindSatisfaction += c.NeedSatisfactionPermille * c.Population;
                }
                cohorts.Add(new CohortView(rules.CohortKinds[kind].Key, kindPopulation, kindEmployed, kindCash, kindPopulation == 0 ? 0 : (int)(kindSatisfaction / kindPopulation)));
                population += kindPopulation;
                employed += kindEmployed;
                household += kindCash;
                satisfaction += kindSatisfaction;
            }
            workforce = population * rules.Labour.WorkforcePermille / 1000;
            long companyCash = 0;
            int companies = 0;
            foreach (Imperium.Sim.Economy.CompanySnapshot c in economy.Companies)
            {
                if (c.CountryId != id) continue;
                companies++;
                companyCash += c.Cash.Milli;
            }
            var goods = ImmutableArray.CreateBuilder<MarketGoodView>();
            foreach (Imperium.Sim.Economy.MarketGoodSnapshot g in economy.Markets[id - 1].Goods)
            {
                long stock = 0;
                foreach (Imperium.Sim.Economy.CompanySnapshot c in economy.Companies)
                {
                    if (c.CountryId == id && c.OutputGood == g.GoodId) stock += c.Stock.Milli;
                }
                goods.Add(new MarketGoodView(new GoodId(g.GoodId), g.Price.Milli, g.Supply.Milli, g.Demand.Milli, g.Volume.Milli, stock, g.GovOrdered.Milli, g.GovFunded.Milli, g.GovBought.Milli, g.StateStock.Milli));
            }
            Imperium.Sim.Economy.CountryFlowSnapshot flow = flows.Countries[id - 1];
            result.Add(new CountryEconomyView(
                country.Id, population, workforce, employed, population == 0 ? 0 : (int)(satisfaction / population), household, companyCash, country.TreasuryMilli, companies,
                cohorts.ToImmutable(), goods.ToImmutable(),
                new CountryFlowView(flow.Wages.Milli, flow.Tax.Milli, flow.PublicSpending.Milli, flow.Dividends.Milli, flow.CapitalInjection.Milli, flow.Purchases.Milli, flow.TreasuryDividends.Milli, flow.TreasuryInjected.Milli, flow.GovernmentPurchases.Milli))
            {
                ProcurableGoodsMask = Imperium.Sim.Economy.EconomyProcurement.Mask(rules),
            });
        }
        return new EconomyView(result.ToImmutable());
    }

    private long _economyTick = -1;
    private Imperium.Sim.Economy.EconomySnapshot? _economyCache;
    private Imperium.Sim.Economy.EconomyFlowSnapshot? _flowsCache;

    private Imperium.Sim.Economy.EconomySnapshot EconomyNow()
    {
        RefreshEconomy();
        return _economyCache!;
    }

    private Imperium.Sim.Economy.EconomyFlowSnapshot FlowsNow()
    {
        RefreshEconomy();
        return _flowsCache!;
    }

    private void RefreshEconomy()
    {
        if (_economyTick == _sim.Tick) return;
        _economyCache = _sim.Economy;
        _flowsCache = _sim.EconomyFlows;
        _economyTick = _sim.Tick;
    }

    private long _hashTick = -1;
    private ulong _hash;

    /// <summary>The state only changes inside <c>RunTick</c>, so one hash per tick serves every snapshot taken at that tick.</summary>
    private ulong Hash()
    {
        if (_hashTick != _sim.Tick)
        {
            _hash = _sim.StateHash();
            _hashTick = _sim.Tick;
        }
        return _hash;
    }

    private bool IsObserver(ControllerId id)
    {
        foreach (ControllerInfo c in _sim.Controllers())
        {
            if (c.Id == id.Value) return c.Kind == Imperium.Sim.ControllerKind.Observer;
        }
        return false;
    }

    private static ControlRelation Relation(int country, ControllerId? viewer, ImmutableArray<ControllerInfo> controllers, ImmutableArray<GrantInfo> grants)
    {
        bool human = false;
        bool ai = false;
        foreach (GrantInfo g in grants)
        {
            if (g.CountryId != country || (g.Permissions & Permissions.Sovereign) == 0) continue;
            if (viewer is { } v && g.Controller == v.Value) return ControlRelation.Self;
            foreach (ControllerInfo c in controllers)
            {
                if (c.Id != g.Controller) continue;
                if (c.Kind == Imperium.Sim.ControllerKind.Human) human = true;
                else ai = true;
            }
        }
        return human ? ControlRelation.Human : ai ? ControlRelation.Ai : ControlRelation.Uncontrolled;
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

    private readonly record struct Pending(long RequestId, Command Command, SimInput Translated);
}
