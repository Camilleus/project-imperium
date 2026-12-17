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
    Money Cash,
    int NeedSatisfactionPermille = 1000);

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
    Quantity Stock,
    int TargetJobs = 0,
    Quantity Sold = default);

/// <summary>One ownership stake. Shares not held by private owners belong to the company country's treasury.</summary>
public readonly record struct StakeSnapshot(int CompanyId, AccountRef Owner, int SharePermille);

public readonly record struct MarketGoodSnapshot(
    int GoodId,
    Money Price,
    Quantity Supply,
    Quantity Demand,
    Quantity Volume,
    Quantity GovOrdered = default,
    Quantity GovFunded = default,
    Quantity GovBought = default,
    Quantity StateStock = default);

public readonly record struct MarketSnapshot(int CountryId, ImmutableArray<MarketGoodSnapshot> Goods);

/// <summary>Money that moved inside one country during the last tick, by ledger category.</summary>
public readonly record struct CountryFlowSnapshot(int CountryId, Money Wages, Money Tax, Money PublicSpending, Money Dividends, Money CapitalInjection, Money Purchases, Money TreasuryDividends = default, Money TreasuryInjected = default, Money GovernmentPurchases = default);

public sealed record EconomyFlowSnapshot(ImmutableArray<Quantity> Produced, ImmutableArray<Quantity> Consumed, Money Wages)
{
    public ImmutableArray<CountryFlowSnapshot> Countries { get; init; } = ImmutableArray<CountryFlowSnapshot>.Empty;
}

/// <summary>Read-only economic state assembled from the ruleset seed and ledger-owned balances.</summary>
public sealed record EconomySnapshot(
    ImmutableArray<CohortSnapshot> Cohorts,
    ImmutableArray<CompanySnapshot> Companies,
    ImmutableArray<MarketSnapshot> Markets,
    Money InitialMoney,
    ImmutableArray<Quantity> InitialStocks,
    ImmutableArray<Quantity> StockTotals)
{
    public ImmutableArray<StakeSnapshot> Stakes { get; init; } = ImmutableArray<StakeSnapshot>.Empty;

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
    public int NeedSatisfaction;
    public long BirthCarry;
    public long DeathCarry;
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
    public int TargetJobs;
    public Quantity SalesAvg;
    public Quantity Sold;
}

internal struct StakeRow
{
    public int CompanyId;
    public AccountRef Owner;
    public int SharePermille;
}

internal sealed partial class EconomyState
{
    private readonly EconomicRules _rules;
    private readonly Ledger _ledger;
    private readonly List<CohortRow> _cohorts = new();
    private readonly List<CompanyRow> _companies = new();
    private readonly List<MarketRow> _markets = new();
    private readonly List<StakeRow> _stakes = new();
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

    internal void AddStake(StakeRow row) => _stakes.Add(row);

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

    internal EconomyFlowSnapshot Flows()
    {
        var produced = new Quantity[_rules.Goods.Length];
        var consumed = new Quantity[_rules.Goods.Length];
        Money wages = Money.Zero;
        int countries = _markets.Count;
        var perCountry = new Money[countries + 1, 9];
        foreach (LedgerEntry entry in _ledger.Entries)
        {
            if (entry.Kind == EntryKind.Produce) produced[entry.Good - 1] += entry.Quantity;
            else if (entry.Kind == EntryKind.Consume) consumed[entry.Good - 1] += entry.Quantity;
            else if (entry.Kind == EntryKind.Transfer)
            {
                var category = (TransferCategory)entry.Category;
                if (category == TransferCategory.Wage) wages += entry.Money;
                if (category == TransferCategory.Dividend && entry.To.Kind == AccountKind.Treasury && entry.To.Id >= 1 && entry.To.Id <= countries) perCountry[entry.To.Id, 6] += entry.Money;
                if (category == TransferCategory.CapitalInjection && entry.From.Kind == AccountKind.Treasury && entry.From.Id >= 1 && entry.From.Id <= countries) perCountry[entry.From.Id, 7] += entry.Money;
                int country = CountryOf(entry.From);
                if (country < 1 || country > countries) continue;
                int column = category switch
                {
                    TransferCategory.Wage => 0,
                    TransferCategory.Tax => 1,
                    TransferCategory.PublicSpending => 2,
                    TransferCategory.Dividend => 3,
                    TransferCategory.CapitalInjection => 4,
                    TransferCategory.GovernmentPurchase => 8,
                    _ => 5,
                };
                perCountry[country, column] += entry.Money;
            }
        }
        var flows = ImmutableArray.CreateBuilder<CountryFlowSnapshot>(countries);
        for (int country = 1; country <= countries; country++)
        {
            flows.Add(new CountryFlowSnapshot(country, perCountry[country, 0], perCountry[country, 1], perCountry[country, 2], perCountry[country, 3], perCountry[country, 4], perCountry[country, 5], perCountry[country, 6], perCountry[country, 7], perCountry[country, 8]));
        }
        return new EconomyFlowSnapshot(ImmutableArray.CreateRange(produced), ImmutableArray.CreateRange(consumed), wages) { Countries = flows.MoveToImmutable() };
    }

    private int CountryOf(AccountRef account)
    {
        switch (account.Kind)
        {
            case AccountKind.Treasury: return account.Id;
            case AccountKind.Cohort:
                foreach (CohortRow row in _cohorts) if (row.Id == account.Id) return row.CountryId;
                return 0;
            case AccountKind.Company:
                foreach (CompanyRow row in _companies) if (row.Id == account.Id) return row.CountryId;
                return 0;
            default: return 0;
        }
    }

    internal EconomySnapshot Snapshot()
    {
        var cohorts = ImmutableArray.CreateBuilder<CohortSnapshot>(_cohorts.Count);
        foreach (CohortRow row in _cohorts)
        {
            cohorts.Add(new CohortSnapshot(row.Id, row.SettlementId, row.CountryId, row.KindIndex, row.Population, row.Employed, row.Jobs, _ledger.Balance(row.Account), row.NeedSatisfaction));
        }
        var companies = ImmutableArray.CreateBuilder<CompanySnapshot>(_companies.Count);
        foreach (CompanyRow row in _companies)
        {
            companies.Add(new CompanySnapshot(row.Id, row.SettlementId, row.CountryId, row.RecipeId, row.OutputGood, row.Capacity, row.Employed, row.Jobs, _ledger.Balance(row.Account), _ledger.Stock(row.Account, row.OutputGood), row.TargetJobs, row.Sold));
        }
        var markets = ImmutableArray.CreateBuilder<MarketSnapshot>(_markets.Count);
        foreach (MarketRow row in _markets)
        {
            var goods = ImmutableArray.CreateBuilder<MarketGoodSnapshot>(_rules.Goods.Length);
            for (int good = 1; good <= _rules.Goods.Length; good++)
            {
                int index = good - 1;
                goods.Add(new MarketGoodSnapshot(good, row.Prices[index], row.Supply[index], row.Demand[index], row.Volume[index], row.GovOrdered[index], row.GovFunded[index], row.GovBought[index], _ledger.Stock(new AccountRef(AccountKind.Treasury, row.CountryId), good)));
            }
            markets.Add(new MarketSnapshot(row.CountryId, goods.MoveToImmutable()));
        }
        var initialStocks = ImmutableArray.CreateRange(_initialStocks);
        var stockTotals = ImmutableArray.CreateBuilder<Quantity>(_rules.Goods.Length);
        for (int good = 1; good <= _rules.Goods.Length; good++) stockTotals.Add(_ledger.TotalStock(good));
        var stakes = ImmutableArray.CreateBuilder<StakeSnapshot>(_stakes.Count);
        foreach (StakeRow stake in _stakes) stakes.Add(new StakeSnapshot(stake.CompanyId, stake.Owner, stake.SharePermille));
        return new EconomySnapshot(cohorts.MoveToImmutable(), companies.MoveToImmutable(), markets.MoveToImmutable(), _initialMoney, initialStocks, stockTotals.MoveToImmutable()) { Stakes = stakes.MoveToImmutable() };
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
            hasher.Add(row.NeedSatisfaction);
            hasher.Add(row.BirthCarry);
            hasher.Add(row.DeathCarry);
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
            hasher.Add(row.TargetJobs);
            hasher.Add(row.SalesAvg);
            hasher.Add(row.Sold);
        }
        hasher.Add(_stakes.Count);
        foreach (StakeRow stake in _stakes)
        {
            hasher.Add(stake.CompanyId);
            hasher.Add((int)stake.Owner.Kind);
            hasher.Add(stake.Owner.Id);
            hasher.Add(stake.SharePermille);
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
                hasher.Add(market.GovOrdered[i]);
                hasher.Add(market.GovFunded[i]);
                hasher.Add(market.GovBought[i]);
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
            GovOrdered = new Quantity[rules.Goods.Length];
            GovFunded = new Quantity[rules.Goods.Length];
            GovBought = new Quantity[rules.Goods.Length];
            for (int i = 0; i < rules.Goods.Length; i++) Prices[i] = rules.Goods[i].BasePrice;
        }

        internal int CountryId;
        internal Money[] Prices;
        internal Quantity[] Supply;
        internal Quantity[] Demand;
        internal Quantity[] Volume;
        internal Quantity[] GovOrdered;
        internal Quantity[] GovFunded;
        internal Quantity[] GovBought;
    }
}
