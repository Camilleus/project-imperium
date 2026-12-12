using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Entities;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;
using Imperium.Core.Random;
using Imperium.Core.Time;
using Imperium.Sim.World;

namespace Imperium.Sim;

/// <summary>
/// The simulation. State is private; it changes only through <see cref="RunTick"/>, whose Input phase applies validated commands.
/// Tick order: Input (commands) -> Economy (daily tax accrual) -> PostTick (advance calendar).
/// </summary>
public sealed class Simulation
{
    public const int MaxTaxBasisPoints = 4000;
    private const int InitialTaxBasisPoints = 1000;
    private static readonly GameDate StartDate = GameDate.From(1, 1, 1);

    private readonly Table<Country, CountryRow> _countries = new();
    private readonly ulong _seed;
    private readonly WorldInfo _world;
    private readonly ulong _worldHash;
    private long _tick;

    private Simulation(ulong seed, WorldInfo world)
    {
        _seed = seed;
        _world = world;
        _worldHash = HashWorld(world);
    }

    public long Tick => _tick;

    public ulong Seed => _seed;

    public GameDate Date => StartDate.AddDays(_tick);

    public static Simulation Create(WorldParams parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.CountryCount < 1 || parameters.CountryCount > WorldGenerator.MaxCountries) throw new ArgumentOutOfRangeException(nameof(parameters), $"CountryCount must be 1..{WorldGenerator.MaxCountries}");
        if (parameters.Players.IsDefault) throw new ArgumentException("Players must be set", nameof(parameters));
        if (parameters.Players.Length > parameters.CountryCount) throw new ArgumentException("More players than countries", nameof(parameters));
        var seen = new HashSet<int>();
        foreach (int player in parameters.Players)
        {
            if (player <= 0 || !seen.Add(player)) throw new ArgumentException("Player ids must be positive and distinct", nameof(parameters));
        }

        WorldInfo world = WorldGenerator.Generate(parameters.Seed, parameters.CountryCount);
        ImmutableArray<string> violations = WorldValidator.Validate(world, parameters.CountryCount);
        if (!violations.IsEmpty) throw new InvalidOperationException("Generated world violates invariants: " + string.Join("; ", violations));

        var sim = new Simulation(parameters.Seed, world);
        for (int i = 0; i < parameters.CountryCount; i++)
        {
            Rng rng = Rng.Derive(parameters.Seed, SystemIds.WorldGen, 0, (uint)i);
            var row = new CountryRow
            {
                Name = "Country " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Controller = i < parameters.Players.Length ? parameters.Players[i] : 0,
                TaxBasisPoints = InitialTaxBasisPoints,
                TaxBase = Money.FromUnits(1000 + rng.NextInt(1000)),
                Treasury = Money.FromUnits(rng.NextInt(500)),
            };
            sim._countries.Add(in row);
        }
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
            builder.Add(new CountryInfo(id.Value, row.Name, row.Controller, row.TaxBasisPoints, row.Treasury));
        }
        return builder.MoveToImmutable();
    }

    /// <summary>Checks a command against current state without changing it.</summary>
    public SimReject Validate(SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        switch (command)
        {
            case SetTaxRateCommand set:
            {
                var id = new Id<Country>(set.CountryId);
                if (!_countries.IsAlive(id)) return SimReject.UnknownTarget;
                if (set.Issuer <= 0 || _countries.Get(id).Controller != set.Issuer) return SimReject.NotController;
                if (set.BasisPoints is < 0 or > MaxTaxBasisPoints) return SimReject.OutOfRange;
                return SimReject.None;
            }
            default:
                return SimReject.UnsupportedCommand;
        }
    }

    /// <summary>Runs one tick. Commands are validated again and applied in the given order; the returned outcomes are parallel to <paramref name="commands"/>.</summary>
    public SimReject[] RunTick(IReadOnlyList<SimCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var outcomes = new SimReject[commands.Count];
        for (int i = 0; i < commands.Count; i++)
        {
            outcomes[i] = Validate(commands[i]);
            if (outcomes[i] == SimReject.None) Apply(commands[i]);
        }

        foreach (Id<Country> id in _countries.AliveIds())
        {
            ref CountryRow row = ref _countries.Get(id);
            row.Treasury += row.TaxBase.MulRatio(row.TaxBasisPoints, 10_000);
        }

        _tick = checked(_tick + 1);
        return outcomes;
    }

    public ulong StateHash()
    {
        var hasher = new StateHasher();
        hasher.Add(_seed);
        hasher.Add(_tick);
        hasher.Add(_worldHash);
        hasher.Add(_countries.Count);
        foreach (Id<Country> id in _countries.AliveIds())
        {
            ref CountryRow row = ref _countries.Get(id);
            hasher.Add(id.Value);
            hasher.Add(row.Controller);
            hasher.Add(row.TaxBasisPoints);
            hasher.Add(row.TaxBase);
            hasher.Add(row.Treasury);
        }
        return hasher.Value;
    }

    private void Apply(SimCommand command)
    {
        switch (command)
        {
            case SetTaxRateCommand set:
                _countries.Get(new Id<Country>(set.CountryId)).TaxBasisPoints = set.BasisPoints;
                break;
            default:
                throw new InvalidOperationException("Unvalidated command reached Apply");
        }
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
