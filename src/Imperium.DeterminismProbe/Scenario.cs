using System;
using System.Collections.Generic;
using Imperium.Core.Entities;
using Imperium.Core.Events;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;
using Imperium.Core.Random;
using Imperium.Core.Time;

namespace Imperium.DeterminismProbe;

/// <summary>
/// Synthetic agrarian economy that exercises every Core primitive: Rng.Derive streams per system/tick/entity, Fixed/Money/Quantity math,
/// Apportion splits, Table tombstones, tiered staggering, the calendar, the event bus (with cascades) and StateHasher.
/// It has no gameplay meaning; its purpose is to produce a long, branching, reproducible state trajectory.
/// </summary>
public sealed class Scenario
{
    public const int InitialSettlements = 12;
    public const int InitialMerchants = 20;
    public const int RegionCount = 3;
    public const int MaxSettlements = 32;
    private const int CapacityPerFertilityUnit = 20_000;

    private const long AbandonmentThreshold = 600;
    private const uint SysSetup = 0;
    private const uint SysWeather = 1;
    private const uint SysTrade = 2;
    private const uint SysHarvest = 3;
    private const uint SysCensus = 5;

    private static readonly Fixed[] Seasonal = BuildSeasonal();

    private readonly ulong _seed;
    private readonly Table<SettlementKind, Settlement> _settlements = new();
    private readonly Table<MerchantKind, Merchant> _merchants = new();
    private readonly EventBus _bus = new();
    private readonly Money _initialMoney;
    private Money _crown;
    private Fixed _weather = Fixed.One;
    private long _famines;
    private long _revolts;
    private long _chronicle;
    private long _foundings;
    private long _abandonments;
    private long _trades;
    private readonly Quantity _initialGrain;
    private readonly long _initialPopulation;
    private Quantity _grainProduced;
    private Quantity _grainEaten;
    private Quantity _grainSpoiled;
    private Quantity _grainDestroyed;
    private long _populationGrowth;
    private long _populationFamineLoss;
    private long _populationAbandoned;

    public Scenario(ulong seed)
    {
        _seed = seed;
        Rng setup = Rng.Derive(seed, SysSetup, 0, 0);
        for (int i = 0; i < InitialSettlements; i++)
        {
            _settlements.Add(new Settlement
            {
                Population = 800 + setup.NextInt(4200),
                Treasury = Money.FromUnits(500 + setup.NextInt(1500)),
                Grain = Quantity.FromUnits(200 + setup.NextInt(800)),
                Fertility = Fixed.FromRatio(50 + setup.NextInt(100), 100),
                Unrest = Fixed.Zero,
                Radius = Fixed.Zero,
                Region = i % RegionCount,
            });
        }
        for (int i = 0; i < InitialMerchants; i++)
        {
            _merchants.Add(new Merchant
            {
                Home = new Id<SettlementKind>(1 + setup.NextInt(InitialSettlements)),
                Cash = Money.FromUnits(100 + setup.NextInt(400)),
                Stock = Quantity.Zero,
            });
        }
        RecomputeRadii();
        _initialMoney = TotalMoney();
        _initialGrain = TotalGrain();
        _initialPopulation = TotalPopulation();

        _bus.Subscribe<FamineEvent>(OnFamine);
        _bus.Subscribe<RevoltEvent>(OnRevolt);
        _bus.Subscribe<ChronicleEvent>(_ => _chronicle++);
    }

    public Money InitialMoney => _initialMoney;

    public ScenarioStats Stats => new(
        _settlements.Count, _merchants.Count, TotalPopulation(), TotalMoney(), _famines, _revolts, _foundings, _abandonments, _trades, _chronicle);

    public void Step(long tick)
    {
        UpdateWeather(tick);
        RunTrade(tick);
        RunHarvest(tick);
        RunTax(tick);
        RunCensus(tick);
        _bus.Flush();
    }

    public ulong Hash(long tick) => ScenarioDigest.Compute(Snapshot(tick));

    public ScenarioSnapshot Snapshot(long tick)
    {
        var settlements = new List<KeyValuePair<Id<SettlementKind>, Settlement>>(_settlements.Count);
        foreach (Id<SettlementKind> id in _settlements.AliveIds()) settlements.Add(new(id, _settlements.Get(id)));
        var merchants = new List<KeyValuePair<Id<MerchantKind>, Merchant>>(_merchants.Count);
        foreach (Id<MerchantKind> id in _merchants.AliveIds()) merchants.Add(new(id, _merchants.Get(id)));
        var header = new ScenarioHeader(
            tick, _weather, _crown, _famines, _revolts, _chronicle, _trades, _foundings, _abandonments,
            _settlements.LastAllocatedId, _merchants.LastAllocatedId);
        return new ScenarioSnapshot(header, settlements, merchants);
    }

    /// <summary>
    /// Returns the first violated invariant, or null. Besides range checks it verifies three double-entry ledgers that are kept
    /// at the mutation sites and compared with the summed state: money, grain and population balance exactly.
    /// </summary>
    public string? CheckInvariants()
    {
        if (TotalMoney() != _initialMoney) return $"money not conserved: {TotalMoney()} != {_initialMoney}";

        Quantity expectedGrain = _initialGrain + _grainProduced - _grainEaten - _grainSpoiled - _grainDestroyed;
        if (TotalGrain() != expectedGrain) return $"grain ledger broken: stock {TotalGrain()} != {expectedGrain}";

        long expectedPopulation = _initialPopulation + _populationGrowth - _populationFamineLoss - _populationAbandoned;
        if (TotalPopulation() != expectedPopulation) return $"population ledger broken: {TotalPopulation()} != {expectedPopulation}";

        List<Id<SettlementKind>> alive = AliveSettlements();
        if (_settlements.Count != alive.Count) return "settlement count does not match alive ids";
        if (_settlements.Count != InitialSettlements + _foundings - _abandonments) return "settlement count does not match foundings and abandonments";
        if (_settlements.LastAllocatedId != InitialSettlements + _foundings) return "settlement ids were reused or skipped";
        if (_settlements.Count > MaxSettlements) return "settlement cap exceeded";
        for (int i = 1; i < alive.Count; i++)
        {
            if (alive[i].Value <= alive[i - 1].Value) return "alive ids are not strictly ascending";
        }
        if (_merchants.Count != InitialMerchants || _merchants.LastAllocatedId != InitialMerchants) return "merchant table changed";

        foreach (Id<SettlementKind> id in alive)
        {
            ref Settlement s = ref _settlements.Get(id);
            if (s.Population < 0) return $"{id} negative population";
            if (s.Treasury < Money.Zero) return $"{id} negative treasury";
            if (s.Grain < Quantity.Zero) return $"{id} negative grain";
            if (s.Unrest < Fixed.Zero || s.Unrest > Fixed.One) return $"{id} unrest out of [0,1]";
            if (s.Fertility < Fixed.FromRatio(50, 100) || s.Fertility > Fixed.FromRatio(150, 100)) return $"{id} fertility out of [0.5,1.5]";
            if (s.Region is < 0 or >= RegionCount) return $"{id} invalid region";
            if (s.Population > Capacity(s) * 2L) return $"{id} population {s.Population} far above capacity";
        }
        foreach (Id<MerchantKind> id in _merchants.AliveIds())
        {
            ref Merchant m = ref _merchants.Get(id);
            if (m.Cash < Money.Zero) return $"{id} negative cash";
            if (m.Stock < Quantity.Zero) return $"{id} negative stock";
        }
        if (_crown < Money.Zero) return "negative crown balance";
        if (_weather < Fixed.FromRatio(30, 100) || _weather > Fixed.FromRatio(120, 100)) return "weather out of [0.3,1.2]";
        return null;
    }

    private static int Capacity(in Settlement s) => (Fixed.FromInt(CapacityPerFertilityUnit) * s.Fertility).ToIntTruncated();

    private static Fixed[] BuildSeasonal()
    {
        int[] percent = { 20, 30, 60, 90, 110, 130, 140, 130, 110, 80, 50, 30 };
        var table = new Fixed[GameDate.MonthsPerYear];
        for (int i = 0; i < table.Length; i++) table[i] = Fixed.FromRatio(percent[i], 100);
        return table;
    }

    private void UpdateWeather(long tick)
    {
        Rng rng = Rng.Derive(_seed, SysWeather, tick, 0);
        Fixed noise = Fixed.FromRatio(30, 100) + rng.NextFixed01() * Fixed.FromRatio(90, 100);
        _weather = Fixed.Clamp(_weather * Fixed.FromRatio(95, 100) + noise * Fixed.FromRatio(5, 100), Fixed.FromRatio(30, 100), Fixed.FromRatio(120, 100));
    }

    private void RunTrade(long tick)
    {
        List<Id<SettlementKind>> alive = AliveSettlements();
        if (alive.Count == 0) return;
        foreach (Id<MerchantKind> id in _merchants.AliveIds())
        {
            if (!Frequency.IsDue(Tier.Weekly, tick, id.Value)) continue;
            Rng rng = Rng.Derive(_seed, SysTrade, tick, (uint)id.Value);
            ref Merchant merchant = ref _merchants.Get(id);
            if (!_settlements.IsAlive(merchant.Home)) merchant.Home = alive[rng.NextInt(alive.Count)];
            if (!rng.Chance(2, 3)) continue;

            ref Settlement home = ref _settlements.Get(merchant.Home);
            Quantity amount = home.Grain.MulRatio(1, 20);
            Money cost = new Money(amount.Milli).Times(GrainPrice(home));
            if (amount > Quantity.Zero && merchant.Cash >= cost)
            {
                merchant.Stock += amount;
                merchant.Cash -= cost;
                home.Grain -= amount;
                home.Treasury += cost;
                _trades++;
            }

            if (merchant.Stock > Quantity.FromUnits(20))
            {
                Id<SettlementKind> targetId = alive[rng.NextInt(alive.Count)];
                ref Settlement target = ref _settlements.Get(targetId);
                Quantity sold = merchant.Stock.MulRatio(1, 2);
                Money revenue = new Money(sold.Milli).Times(GrainPrice(target));
                if (target.Treasury >= revenue)
                {
                    merchant.Stock -= sold;
                    merchant.Cash += revenue;
                    target.Grain += sold;
                    target.Treasury -= revenue;
                    _trades++;
                }
            }
        }
    }

    private static Fixed GrainPrice(in Settlement s)
    {
        long units = Math.Max(1L, s.Grain.Milli / Quantity.Scale);
        Fixed scarcity = Fixed.FromRatio(s.Population, units);
        return Fixed.Clamp(scarcity, Fixed.FromRatio(1, 2), Fixed.FromInt(4));
    }

    private void RunHarvest(long tick)
    {
        GameDate date = new(tick);
        foreach (Id<SettlementKind> id in _settlements.AliveIds())
        {
            if (!Frequency.IsDue(Tier.Monthly, tick, id.Value)) continue;
            Rng rng = Rng.Derive(_seed, SysHarvest, tick, (uint)id.Value);
            ref Settlement s = ref _settlements.Get(id);

            Fixed factor = s.Fertility * _weather * Seasonal[date.Month - 1];
            Quantity produced = Quantity.FromUnits(s.Population).Times(factor).MulRatio(4, 5);
            Quantity need = Quantity.FromUnits(s.Population).MulRatio(7, 20);
            Quantity spoiled = s.Grain.MulRatio(1, 10);
            s.Grain = s.Grain + produced - spoiled;
            _grainProduced += produced;
            _grainSpoiled += spoiled;

            if (s.Grain >= need)
            {
                s.Grain -= need;
                _grainEaten += need;
                Fixed rate = Fixed.FromRatio(rng.NextInt(25), 1000);
                Fixed room = Fixed.One - Fixed.FromRatio(s.Population, Math.Max(1, Capacity(s)));
                long growth = (Fixed.FromInt(checked((int)s.Population)) * rate * room).ToIntTruncated();
                s.Population += growth;
                _populationGrowth += growth;
                s.Unrest = Fixed.Max(Fixed.Zero, s.Unrest - Fixed.FromRatio(2, 100));
            }
            else
            {
                _grainEaten += s.Grain;
                s.Grain = Quantity.Zero;
                _bus.Publish(new FamineEvent(id));
            }
        }
    }

    private void RunTax(long tick)
    {
        foreach (Id<SettlementKind> id in _settlements.AliveIds())
        {
            if (!Frequency.IsDue(Tier.Quarterly, tick, id.Value)) continue;
            ref Settlement s = ref _settlements.Get(id);
            Money tax = s.Treasury.MulRatio(5, 100);
            s.Treasury -= tax;
            _crown += tax;
        }

        if (tick > 0 && Frequency.IsDue(Tier.Yearly, tick, 0) && _crown > Money.Zero)
        {
            List<Id<SettlementKind>> alive = AliveSettlements();
            var weights = new long[alive.Count];
            long total = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                weights[i] = _settlements.Get(alive[i]).Population;
                total += weights[i];
            }
            if (total > 0)
            {
                var shares = new Money[alive.Count];
                Money.Split(_crown, weights, shares);
                for (int i = 0; i < alive.Count; i++) _settlements.Get(alive[i]).Treasury += shares[i];
                _crown = Money.Zero;
            }
        }
    }

    private void RunCensus(long tick)
    {
        if (tick > 0 && Frequency.IsDue(Tier.Yearly, tick, 0))
        {
            foreach (Id<SettlementKind> id in AliveSettlements())
            {
                Rng rng = Rng.Derive(_seed, SysCensus, tick, (uint)id.Value);
                ref Settlement parent = ref _settlements.Get(id);
                if (_settlements.Count >= MaxSettlements || parent.Population < 2000 || !rng.Chance(1, 3)) continue;

                long childPopulation = parent.Population / 3;
                Money childMoney = parent.Treasury.MulRatio(1, 3);
                Quantity childGrain = parent.Grain.MulRatio(1, 3);
                var child = new Settlement
                {
                    Population = childPopulation,
                    Treasury = childMoney,
                    Grain = childGrain,
                    Fertility = Fixed.FromRatio(50 + rng.NextInt(101), 100),
                    Unrest = Fixed.Zero,
                    Radius = Fixed.Zero,
                    Region = parent.Region,
                };
                parent.Population -= childPopulation;
                parent.Treasury -= childMoney;
                parent.Grain -= childGrain;
                _settlements.Add(child);
                _foundings++;
                _bus.Publish(new ChronicleEvent(tick, 1));
            }

            foreach (Id<SettlementKind> id in AliveSettlements())
            {
                Settlement s = _settlements.Get(id);
                if (s.Population >= AbandonmentThreshold) continue;
                _crown += s.Treasury;
                _populationAbandoned += s.Population;
                _grainDestroyed += s.Grain;
                _settlements.Remove(id);
                _abandonments++;
                _bus.Publish(new ChronicleEvent(tick, 2));
            }
            RecomputeRadii();
        }

        if (tick > 0 && Frequency.IsDue(Tier.Decadal, tick, 0)) _bus.Publish(new ChronicleEvent(tick, 3));
    }

    private void OnFamine(FamineEvent e)
    {
        if (!_settlements.IsAlive(e.Settlement)) return;
        _famines++;
        ref Settlement s = ref _settlements.Get(e.Settlement);
        long lost = (Fixed.FromInt(checked((int)s.Population)) * Fixed.FromRatio(4, 100)).ToIntTruncated();
        s.Population -= lost;
        _populationFamineLoss += lost;
        s.Unrest = Fixed.Min(Fixed.One, s.Unrest + Fixed.FromRatio(15, 100));
        if (s.Unrest > Fixed.FromRatio(1, 2)) _bus.Publish(new RevoltEvent(e.Settlement));
    }

    private void OnRevolt(RevoltEvent e)
    {
        if (!_settlements.IsAlive(e.Settlement)) return;
        _revolts++;
        ref Settlement rebel = ref _settlements.Get(e.Settlement);
        Money loot = rebel.Treasury.Times(Fixed.FromRatio(1, 2));
        rebel.Treasury -= loot;
        rebel.Unrest = Fixed.Zero;

        var neighbours = new List<Id<SettlementKind>>();
        var weights = new List<long>();
        foreach (Id<SettlementKind> id in _settlements.AliveIds())
        {
            ref Settlement other = ref _settlements.Get(id);
            if (id == e.Settlement || other.Region != rebel.Region || other.Population <= 0) continue;
            neighbours.Add(id);
            weights.Add(other.Population);
        }
        if (neighbours.Count == 0)
        {
            _crown += loot;
        }
        else
        {
            var shares = new Money[neighbours.Count];
            Money.Split(loot, weights.ToArray(), shares);
            for (int i = 0; i < neighbours.Count; i++) _settlements.Get(neighbours[i]).Treasury += shares[i];
        }
        _bus.Publish(new ChronicleEvent(0, 4));
    }

    private void RecomputeRadii()
    {
        foreach (Id<SettlementKind> id in _settlements.AliveIds())
        {
            ref Settlement s = ref _settlements.Get(id);
            s.Radius = Fixed.FromInt(checked((int)Math.Max(0L, s.Population))).Sqrt();
        }
    }

    private List<Id<SettlementKind>> AliveSettlements()
    {
        var list = new List<Id<SettlementKind>>(_settlements.Count);
        foreach (Id<SettlementKind> id in _settlements.AliveIds()) list.Add(id);
        return list;
    }

    private long TotalPopulation()
    {
        long sum = 0;
        foreach (Id<SettlementKind> id in _settlements.AliveIds()) sum += _settlements.Get(id).Population;
        return sum;
    }

    private Quantity TotalGrain()
    {
        Quantity sum = Quantity.Zero;
        foreach (Id<SettlementKind> id in _settlements.AliveIds()) sum += _settlements.Get(id).Grain;
        foreach (Id<MerchantKind> id in _merchants.AliveIds()) sum += _merchants.Get(id).Stock;
        return sum;
    }

    private Money TotalMoney()
    {
        Money sum = _crown;
        foreach (Id<SettlementKind> id in _settlements.AliveIds()) sum += _settlements.Get(id).Treasury;
        foreach (Id<MerchantKind> id in _merchants.AliveIds()) sum += _merchants.Get(id).Cash;
        return sum;
    }
}

public readonly record struct ScenarioStats(
    int Settlements, int Merchants, long Population, Money TotalMoney, long Famines, long Revolts, long Foundings, long Abandonments, long Trades, long ChronicleEntries);
