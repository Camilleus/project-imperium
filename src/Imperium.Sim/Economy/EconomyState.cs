using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;

namespace Imperium.Sim.Economy;

public readonly record struct CohortSnapshot(
    int Id,
    int SettlementId,
    int CountryId,
    int KindIndex,
    long Population,
    int Employed,
    int Jobs,
    Money Cash);

public readonly record struct CompanySnapshot(
    int Id,
    int SettlementId,
    int CountryId,
    int RecipeId,
    int OutputGood,
    Quantity Capacity,
    int Employed,
    int Jobs,
    Money Cash,
    Quantity Stock);

public readonly record struct MarketGoodSnapshot(
    int GoodId,
    Money Price,
    Quantity Supply,
    Quantity Demand,
    Quantity Volume);

public readonly record struct MarketSnapshot(int CountryId, ImmutableArray<MarketGoodSnapshot> Goods);

/// <summary>Read-only economic state assembled from the ruleset seed and ledger-owned balances.</summary>
public sealed record EconomySnapshot(
    ImmutableArray<CohortSnapshot> Cohorts,
    ImmutableArray<CompanySnapshot> Companies,
    ImmutableArray<MarketSnapshot> Markets,
    Money InitialMoney,
    ImmutableArray<Quantity> InitialStocks)
{
    public long Population
    {
        get
        {
            long total = 0;
            foreach (CohortSnapshot cohort in Cohorts) total = checked(total + cohort.Population);
            return total;
        }
    }
}

internal struct CohortRow
{
    public int Id;
    public int SettlementId;
    public int CountryId;
    public int KindIndex;
    public long Population;
    public int Employed;
    public int Jobs;
    public AccountRef Account;
}

internal struct CompanyRow
{
    public int Id;
    public int SettlementId;
    public int CountryId;
    public int RecipeId;
    public int OutputGood;
    public Quantity Capacity;
    public int Employed;
    public int Jobs;
    public AccountRef Account;
}

internal sealed class EconomyState
{
    private readonly EconomicRules _rules;
    private readonly Ledger _ledger;
    private readonly List<CohortRow> _cohorts = new();
    private readonly List<CompanyRow> _companies = new();
    private readonly List<MarketRow> _markets = new();
    private Quantity[] _initialStocks;
    private Money _initialMoney;

    internal EconomyState(EconomicRules rules, Ledger ledger, Quantity[] initialStocks, Money initialMoney)
    {
        _rules = rules;
        _ledger = ledger;
        _initialStocks = (Quantity[])initialStocks.Clone();
        _initialMoney = initialMoney;
    }

    internal IReadOnlyList<CohortRow> CohortRows => _cohorts;

    internal IReadOnlyList<CompanyRow> CompanyRows => _companies;

    internal EconomicRules Rules => _rules;

    internal Ledger Ledger => _ledger;

    internal void AddCohort(CohortRow row) => _cohorts.Add(row);

    internal void AddCompany(CompanyRow row) => _companies.Add(row);

    internal void AddMarket(MarketRow row) => _markets.Add(row);

    internal void CompleteSeed(Money initialMoney, Quantity[] initialStocks)
    {
        _initialMoney = initialMoney;
        _initialStocks = (Quantity[])initialStocks.Clone();
    }

    internal CohortRow Cohort(int index) => _cohorts[index];

    internal void SetCohort(int index, CohortRow row) => _cohorts[index] = row;

    internal CompanyRow Company(int index) => _companies[index];

    internal void SetCompany(int index, CompanyRow row) => _companies[index] = row;

    internal MarketRow Market(int index) => _markets[index];

    internal EconomySnapshot Snapshot()
    {
        var cohorts = ImmutableArray.CreateBuilder<CohortSnapshot>(_cohorts.Count);
        foreach (CohortRow row in _cohorts)
        {
            cohorts.Add(new CohortSnapshot(row.Id, row.SettlementId, row.CountryId, row.KindIndex, row.Population, row.Employed, row.Jobs, _ledger.Balance(row.Account)));
        }
        var companies = ImmutableArray.CreateBuilder<CompanySnapshot>(_companies.Count);
        foreach (CompanyRow row in _companies)
        {
            companies.Add(new CompanySnapshot(row.Id, row.SettlementId, row.CountryId, row.RecipeId, row.OutputGood, row.Capacity, row.Employed, row.Jobs, _ledger.Balance(row.Account), _ledger.Stock(row.Account, row.OutputGood)));
        }
        var markets = ImmutableArray.CreateBuilder<MarketSnapshot>(_markets.Count);
        foreach (MarketRow row in _markets)
        {
            var goods = ImmutableArray.CreateBuilder<MarketGoodSnapshot>(_rules.Goods.Length);
            for (int good = 1; good <= _rules.Goods.Length; good++)
            {
                int index = good - 1;
                goods.Add(new MarketGoodSnapshot(good, row.Prices[index], row.Supply[index], row.Demand[index], row.Volume[index]));
            }
            markets.Add(new MarketSnapshot(row.CountryId, goods.MoveToImmutable()));
        }
        var initialStocks = ImmutableArray.CreateRange(_initialStocks);
        return new EconomySnapshot(cohorts.MoveToImmutable(), companies.MoveToImmutable(), markets.MoveToImmutable(), _initialMoney, initialStocks);
    }

    internal void AddTo(ref StateHasher hasher)
    {
        hasher.Add(_initialMoney);
        hasher.Add(_initialStocks.Length);
        foreach (Quantity stock in _initialStocks) hasher.Add(stock);
        hasher.Add(_cohorts.Count);
        foreach (CohortRow row in _cohorts)
        {
            hasher.Add(row.Id);
            hasher.Add(row.SettlementId);
            hasher.Add(row.CountryId);
            hasher.Add(row.KindIndex);
            hasher.Add(row.Population);
            hasher.Add(row.Employed);
            hasher.Add(row.Jobs);
            hasher.Add((int)row.Account.Kind);
            hasher.Add(row.Account.Id);
        }
        hasher.Add(_companies.Count);
        foreach (CompanyRow row in _companies)
        {
            hasher.Add(row.Id);
            hasher.Add(row.SettlementId);
            hasher.Add(row.CountryId);
            hasher.Add(row.RecipeId);
            hasher.Add(row.OutputGood);
            hasher.Add(row.Capacity);
            hasher.Add(row.Employed);
            hasher.Add(row.Jobs);
            hasher.Add((int)row.Account.Kind);
            hasher.Add(row.Account.Id);
        }
        hasher.Add(_markets.Count);
        foreach (MarketRow market in _markets)
        {
            hasher.Add(market.CountryId);
            for (int i = 0; i < _rules.Goods.Length; i++)
            {
                hasher.Add(market.Prices[i]);
                hasher.Add(market.Supply[i]);
                hasher.Add(market.Demand[i]);
                hasher.Add(market.Volume[i]);
            }
        }
    }

    internal sealed class MarketRow
    {
        internal MarketRow(int countryId, EconomicRules rules)
        {
            CountryId = countryId;
            Prices = new Money[rules.Goods.Length];
            Supply = new Quantity[rules.Goods.Length];
            Demand = new Quantity[rules.Goods.Length];
            Volume = new Quantity[rules.Goods.Length];
            for (int i = 0; i < rules.Goods.Length; i++) Prices[i] = rules.Goods[i].BasePrice;
        }

        internal int CountryId;
        internal Money[] Prices;
        internal Quantity[] Supply;
        internal Quantity[] Demand;
        internal Quantity[] Volume;
    }
}
