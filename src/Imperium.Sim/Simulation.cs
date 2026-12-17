using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Entities;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;
using Imperium.Core.Random;
using Imperium.Core.Time;
using Imperium.Sim.Economy;
using Imperium.Sim.History;
using Imperium.Sim.World;

namespace Imperium.Sim;

/// <summary>
/// The simulation. State is private; it changes only through <see cref="RunTick"/>, whose Input phase applies validated commands.
/// Tick order: Input (commands) -> Production and wages (taxed) -> Markets (households, firms and the treasury buy), delivery of public purchases, consumption -> monthly (dividends, public spending, demography) -> PostTick (advance calendar).
/// </summary>
public sealed class Simulation
{
    public const int MaxTaxBasisPoints = 4000;
    private static readonly GameDate StartDate = GameDate.From(1, 1, 1);

    private readonly Table<Country, CountryRow> _countries = new();
    private readonly ulong _seed;
    private readonly WorldInfo _world;
    private readonly ulong _worldHash;
    private readonly Ruleset _ruleset;
    private readonly WorldIdentity _identity;
    private readonly List<ControllerInfo> _controllers = new();
    private readonly List<GrantInfo> _grants = new();
    private readonly Ledger _ledger = new();
    private readonly HistoryArchive _history = new();
    private EconomyState? _economy;
    private long _tick;

    private Simulation(ulong seed, WorldInfo world, Ruleset ruleset)
    {
        _seed = seed;
        _world = world;
        _ruleset = ruleset;
        _worldHash = HashWorld(world);
        _identity = new WorldIdentity(ruleset.WorldKey, ruleset.ScenarioKey, ruleset.Key, ruleset.Version, ContentManifest.Hash(ruleset, world));
    }

    public long Tick => _tick;

    public ulong Seed => _seed;

    public WorldIdentity Identity => _identity;

    public Ruleset Ruleset => _ruleset;

    public EconomySnapshot Economy => (_economy ?? throw new InvalidOperationException("Economy has not been seeded")).Snapshot();

    public EconomyFlowSnapshot EconomyFlows => (_economy ?? throw new InvalidOperationException("Economy has not been seeded")).Flows();

    /// <summary>Read-only experiment diagnostics derived from the last tick's ledger and the current state. Not part of the state hash.</summary>
    public EconomyDiagnostics Diagnostics => (_economy ?? throw new InvalidOperationException("Economy has not been seeded")).Diagnostics();

    /// <summary>The append-only register of everything the simulation has established. Read-only to callers; the state hash covers it.</summary>
    public HistoryArchive History => _history;

    public GameDate Date => StartDate.AddDays(_tick);

    public static Simulation Create(WorldParams parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Ruleset ruleset = parameters.Ruleset ?? Ruleset.HistoricalM1;
        if (ruleset.Economy is null) ruleset = ruleset with { Economy = HistoricalRuleset.Economy };
        ruleset.Validate();
        if (parameters.CountryCount < 1 || parameters.CountryCount > WorldGenerator.MaxCountries) throw new ArgumentOutOfRangeException(nameof(parameters), $"CountryCount must be 1..{WorldGenerator.MaxCountries}");
        if (parameters.Players.IsDefault) throw new ArgumentException("Players must be set", nameof(parameters));
        if (parameters.Players.Length > parameters.CountryCount) throw new ArgumentException("More players than countries", nameof(parameters));
        if (parameters.Spectator && parameters.Players.Length != 0) throw new ArgumentException("A spectator world has no human players", nameof(parameters));
        var seen = new HashSet<int>();
        foreach (int player in parameters.Players)
        {
            if (player <= 0 || !seen.Add(player)) throw new ArgumentException("Player ids must be positive and distinct", nameof(parameters));
        }

        WorldInfo world = WorldGenerator.Generate(parameters.Seed, parameters.CountryCount, ruleset.Rules.GuaranteedDeposits);
        ImmutableArray<string> violations = WorldValidator.Validate(world, parameters.CountryCount, ruleset.Rules.GuaranteedDeposits);
        if (!violations.IsEmpty) throw new InvalidOperationException("Generated world violates invariants: " + string.Join("; ", violations));

        var sim = new Simulation(parameters.Seed, world, ruleset);
        for (int i = 0; i < parameters.CountryCount; i++)
        {
            Rng rng = Rng.Derive(parameters.Seed, SystemIds.WorldGen, 0, (uint)i);
            var row = new CountryRow
            {
                Name = "Country " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                TaxBasisPoints = ruleset.Rules.InitialTaxBasisPoints,
                SpendingPermille = ruleset.Rules.InitialSpendingPermille,
            };
            Id<Country> countryId = sim._countries.Add(in row);
            sim._history.Append(0, HistoryEventType.CountryFounded, countryId.Value);
            var treasury = new AccountRef(AccountKind.Treasury, countryId.Value);
            sim._ledger.Open(treasury);
            Money endowment = Money.FromUnits(rng.NextInt(500));
            if (endowment > Money.Zero) sim._ledger.Mint(treasury, endowment, MintCategory.InitialEndowment);
        }

        sim._economy = EconomySeeder.Seed(parameters.Seed, world, ruleset.Economy!, sim._ledger, parameters.CountryCount);

        int nextAi = 0;
        foreach (int player in parameters.Players) nextAi = Math.Max(nextAi, player);
        for (int i = 0; i < parameters.CountryCount; i++)
        {
            int controller;
            ControllerKind kind;
            if (i < parameters.Players.Length)
            {
                controller = parameters.Players[i];
                kind = ControllerKind.Human;
            }
            else
            {
                controller = checked(++nextAi);
                kind = ControllerKind.Ai;
            }
            sim.InsertController(new ControllerInfo(controller, kind));
            sim.InsertGrant(new GrantInfo(controller, i + 1, Permissions.Sovereign));
        }
        if (parameters.Spectator) sim.InsertController(new ControllerInfo(checked(++nextAi), ControllerKind.Observer));
        return sim;
    }

    /// <summary>The generated world: map, goods, provinces and settlements. Immutable.</summary>
    public WorldInfo World() => _world;

    public ImmutableArray<CountryInfo> Countries()
    {
        ImmutableArray<CountryInfo>.Builder builder = ImmutableArray.CreateBuilder<CountryInfo>(_countries.Count);
        foreach (Id<Country> id in _countries.AliveIds())
        {
            ref CountryRow row = ref _countries.Get(id);
            builder.Add(new CountryInfo(id.Value, row.Name, row.TaxBasisPoints, _ledger.Balance(new AccountRef(AccountKind.Treasury, id.Value)), row.SpendingPermille, row.PurchaseBudgetPermille, row.PurchaseGoodsMask));
        }
        return builder.MoveToImmutable();
    }

    /// <summary>Recomputed from scratch on every read: total money, issuance, and every ledger conservation violation.</summary>
    public EconomyAudit Audit => new(_ledger.TotalMoney(), _ledger.TotalMinted, _ledger.TotalBurned, _ledger.Verify());

    /// <summary>Registered controllers in ascending id order.</summary>
    public ImmutableArray<ControllerInfo> Controllers() => _controllers.ToImmutableArray();

    /// <summary>Grants ordered by country, then controller.</summary>
    public ImmutableArray<GrantInfo> Grants() => _grants.ToImmutableArray();

    /// <summary>Checks an input against current state without changing it. Controller commands are authorized first against grants, then against rules.</summary>
    public SimReject Validate(SimInput command)
    {
        ArgumentNullException.ThrowIfNull(command);
        switch (command)
        {
            case SetTaxRateCommand set:
            {
                var id = new Id<Country>(set.CountryId);
                if (!_countries.IsAlive(id)) return SimReject.UnknownTarget;
                if (FindController(set.Issuer) < 0) return SimReject.UnknownController;
                if (!HasPermission(set.Issuer, set.CountryId, Permissions.Sovereign)) return SimReject.NotAuthorized;
                if (set.BasisPoints < 0 || set.BasisPoints > _ruleset.Rules.MaxTaxBasisPoints) return SimReject.OutOfRange;
                return SimReject.None;
            }
            case SetPublicSpendingCommand spend:
            {
                var id = new Id<Country>(spend.CountryId);
                if (!_countries.IsAlive(id)) return SimReject.UnknownTarget;
                if (FindController(spend.Issuer) < 0) return SimReject.UnknownController;
                if (!HasPermission(spend.Issuer, spend.CountryId, Permissions.Sovereign)) return SimReject.NotAuthorized;
                if (spend.Permille < 0 || spend.Permille > 1000) return SimReject.OutOfRange;
                return SimReject.None;
            }
            case SetGovernmentPurchasesCommand buy:
            {
                var id = new Id<Country>(buy.CountryId);
                if (!_countries.IsAlive(id)) return SimReject.UnknownTarget;
                if (FindController(buy.Issuer) < 0) return SimReject.UnknownController;
                if (!HasPermission(buy.Issuer, buy.CountryId, Permissions.Sovereign)) return SimReject.NotAuthorized;
                if (buy.BudgetPermille < 0 || buy.BudgetPermille > 1000) return SimReject.OutOfRange;
                if (buy.GoodsMask < 0 || (buy.GoodsMask & ~EconomyState.ProcurableGoodsMask(_ruleset.Economy!)) != 0) return SimReject.OutOfRange;
                return SimReject.None;
            }
            case RegisterControllerCommand reg:
                if (reg.Controller <= 0 || !Enum.IsDefined(reg.Kind)) return SimReject.OutOfRange;
                return FindController(reg.Controller) >= 0 ? SimReject.Conflict : SimReject.None;
            case GrantControlCommand grant:
                if (FindController(grant.Controller) < 0) return SimReject.UnknownController;
                if (_controllers[FindController(grant.Controller)].Kind == ControllerKind.Observer) return SimReject.NotAuthorized;
                if (!_countries.IsAlive(new Id<Country>(grant.CountryId))) return SimReject.UnknownTarget;
                if (grant.Permissions == Permissions.None || (grant.Permissions & ~Permissions.Sovereign) != 0) return SimReject.OutOfRange;
                return FindGrant(grant.Controller, grant.CountryId) >= 0 ? SimReject.Conflict : SimReject.None;
            case RevokeControlCommand revoke:
                return FindGrant(revoke.Controller, revoke.CountryId) >= 0 ? SimReject.None : SimReject.UnknownTarget;
            default:
                return SimReject.UnsupportedCommand;
        }
    }

    /// <summary>Runs one tick. Commands are validated again and applied in the given order; the returned outcomes are parallel to <paramref name="commands"/>.</summary>
    public SimReject[] RunTick(IReadOnlyList<SimInput> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        _ledger.BeginTick(_tick);
        var outcomes = new SimReject[commands.Count];
        for (int i = 0; i < commands.Count; i++)
        {
            outcomes[i] = Validate(commands[i]);
            if (outcomes[i] == SimReject.None) Apply(commands[i]);
        }

        EconomyState economy = _economy ?? throw new InvalidOperationException("Economy has not been seeded");
        int[] taxes = new int[_countries.Count + 1];
        int[] spending = new int[_countries.Count + 1];
        int[] purchaseBudget = new int[_countries.Count + 1];
        int[] purchaseMask = new int[_countries.Count + 1];
        foreach (Id<Country> id in _countries.AliveIds())
        {
            ref CountryRow row = ref _countries.Get(id);
            taxes[id.Value] = row.TaxBasisPoints;
            spending[id.Value] = row.SpendingPermille;
            purchaseBudget[id.Value] = row.PurchaseBudgetPermille;
            purchaseMask[id.Value] = row.PurchaseGoodsMask;
        }
        economy.RunProduction(taxes);
        economy.RunMarketsAndConsumption(purchaseBudget, purchaseMask);
        economy.RunCirculation(spending);
        if ((_tick + 1) % GameDate.DaysPerMonth == 0) economy.RunMonthly();

        _tick = checked(_tick + 1);
        return outcomes;
    }

    public ulong StateHash()
    {
        var hasher = new StateHasher();
        hasher.Add(_seed);
        hasher.Add(_tick);
        hasher.Add(_worldHash);
        hasher.Add(_identity.ManifestHash);
        hasher.Add(_controllers.Count);
        foreach (ControllerInfo c in _controllers)
        {
            hasher.Add(c.Id);
            hasher.Add((int)c.Kind);
        }
        hasher.Add(_grants.Count);
        foreach (GrantInfo g in _grants)
        {
            hasher.Add(g.CountryId);
            hasher.Add(g.Controller);
            hasher.Add((int)g.Permissions);
        }
        hasher.Add(_countries.Count);
        foreach (Id<Country> id in _countries.AliveIds())
        {
            ref CountryRow row = ref _countries.Get(id);
            hasher.Add(id.Value);
            hasher.Add(row.TaxBasisPoints);
            hasher.Add(row.SpendingPermille);
            hasher.Add(row.PurchaseBudgetPermille);
            hasher.Add(row.PurchaseGoodsMask);
        }
        _history.AddTo(ref hasher);
        _ledger.AddTo(ref hasher);
        (_economy ?? throw new InvalidOperationException("Economy has not been seeded")).AddTo(ref hasher);
        return hasher.Value;
    }

    private int FindController(int id)
    {
        int index = _controllers.BinarySearch(new ControllerInfo(id, 0), ControllerOrder.Instance);
        return index;
    }

    private int FindGrant(int controller, int country) => _grants.BinarySearch(new GrantInfo(controller, country, 0), GrantOrder.Instance);

    private bool HasPermission(int controller, int country, Permissions needed)
    {
        int index = FindGrant(controller, country);
        return index >= 0 && (_grants[index].Permissions & needed) == needed;
    }

    private void InsertController(ControllerInfo info) => _controllers.Insert(~FindController(info.Id), info);

    private void InsertGrant(GrantInfo info) => _grants.Insert(~FindGrant(info.Controller, info.CountryId), info);

    private sealed class ControllerOrder : IComparer<ControllerInfo>
    {
        public static readonly ControllerOrder Instance = new();

        public int Compare(ControllerInfo x, ControllerInfo y) => x.Id.CompareTo(y.Id);
    }

    private sealed class GrantOrder : IComparer<GrantInfo>
    {
        public static readonly GrantOrder Instance = new();

        public int Compare(GrantInfo x, GrantInfo y)
        {
            int byCountry = x.CountryId.CompareTo(y.CountryId);
            return byCountry != 0 ? byCountry : x.Controller.CompareTo(y.Controller);
        }
    }

    private void Apply(SimInput command)
    {
        switch (command)
        {
            case RegisterControllerCommand reg:
                InsertController(new ControllerInfo(reg.Controller, reg.Kind));
                break;
            case GrantControlCommand grant:
                InsertGrant(new GrantInfo(grant.Controller, grant.CountryId, grant.Permissions));
                break;
            case RevokeControlCommand revoke:
                _grants.RemoveAt(FindGrant(revoke.Controller, revoke.CountryId));
                break;
            case SetTaxRateCommand set:
            {
                ref CountryRow row = ref _countries.Get(new Id<Country>(set.CountryId));
                if (row.TaxBasisPoints != set.BasisPoints)
                {
                    Record(HistoryEventType.TaxRateChanged, set.CountryId, ("old", row.TaxBasisPoints), ("new", set.BasisPoints));
                    row.TaxBasisPoints = set.BasisPoints;
                }
                break;
            }
            case SetPublicSpendingCommand spend:
            {
                ref CountryRow row = ref _countries.Get(new Id<Country>(spend.CountryId));
                if (row.SpendingPermille != spend.Permille)
                {
                    Record(HistoryEventType.PublicSpendingChanged, spend.CountryId, ("old", row.SpendingPermille), ("new", spend.Permille));
                    row.SpendingPermille = spend.Permille;
                }
                break;
            }
            case SetGovernmentPurchasesCommand buy:
            {
                ref CountryRow row = ref _countries.Get(new Id<Country>(buy.CountryId));
                if (row.PurchaseBudgetPermille != buy.BudgetPermille || row.PurchaseGoodsMask != buy.GoodsMask)
                {
                    Record(
                        HistoryEventType.GovernmentPurchasesChanged,
                        buy.CountryId,
                        ("oldBudget", row.PurchaseBudgetPermille),
                        ("newBudget", buy.BudgetPermille),
                        ("oldGoods", row.PurchaseGoodsMask),
                        ("newGoods", buy.GoodsMask));
                    row.PurchaseBudgetPermille = buy.BudgetPermille;
                    row.PurchaseGoodsMask = buy.GoodsMask;
                }
                break;
            }
            default:
                throw new InvalidOperationException("Unvalidated command reached Apply");
        }
    }

    private void Record(HistoryEventType type, int country, params (string Key, long Value)[] data)
    {
        ImmutableArray<HistoryField>.Builder fields = ImmutableArray.CreateBuilder<HistoryField>(data.Length);
        foreach ((string key, long value) in data) fields.Add(new HistoryField(key, value));
        _history.Append(_tick, type, country, data: fields.MoveToImmutable());
    }

    private static ulong HashWorld(WorldInfo world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Map.Width);
        hasher.Add(world.Map.Height);
        foreach (int province in world.Map.CellProvince) hasher.Add(province);
        foreach (ProvinceInfo p in world.Provinces)
        {
            hasher.Add(p.Id);
            hasher.Add(p.Owner);
            AddText(ref hasher, p.Name);
            AddText(ref hasher, p.Terrain);
            hasher.Add(p.Coastal ? 1 : 0);
            hasher.Add(p.HasRiver ? 1 : 0);
            hasher.Add(p.CenterX);
            hasher.Add(p.CenterY);
            hasher.Add(p.Neighbours.Length);
            foreach (int n in p.Neighbours) hasher.Add(n);
            hasher.Add(p.Deposits.Length);
            foreach (DepositInfo d in p.Deposits)
            {
                hasher.Add(d.GoodId);
                hasher.Add(d.Richness);
            }
        }
        foreach (SettlementInfo s in world.Settlements)
        {
            hasher.Add(s.Id);
            hasher.Add(s.Province);
            AddText(ref hasher, s.Name);
            AddText(ref hasher, s.Kind);
            hasher.Add(s.Population);
            hasher.Add(s.X);
            hasher.Add(s.Y);
        }
        return hasher.Value;
    }

    private static void AddText(ref StateHasher hasher, string text)
    {
        hasher.Add(text.Length);
        foreach (char c in text) hasher.Add((int)c);
    }
}
