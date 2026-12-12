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

public sealed record EconomyFlowSnapshot(ImmutableArray<Quantity> Produced, ImmutableArray<Quantity> Consumed, Money Wages);

/// <summary>Read-only economic state assembled from the ruleset seed and ledger-owned balances.</summary>
public sealed record EconomySnapshot(
    ImmutableArray<CohortSnapshot> Cohorts,
    ImmutableArray<CompanySnapshot> Companies,
    ImmutableArray<MarketSnapshot> Markets,
    Money InitialMoney,
    ImmutableArray<Quantity> InitialStocks,
    ImmutableArray<Quantity> StockTotals)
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

    internal void RunProduction()
    {
        for (int i = 0; i < _cohorts.Count; i++)
        {
            CohortRow cohort = _cohorts[i];
            cohort.Employed = 0;
            cohort.Jobs = 0;
            _cohorts[i] = cohort;
        }

        for (int companyIndex = 0; companyIndex < _companies.Count; companyIndex++)
        {
            CompanyRow company = _companies[companyIndex];
            company.Employed = 0;
            int affordable = (int)Math.Min(int.MaxValue, _ledger.Balance(company.Account).Milli / _rules.WagePerWorker.Milli);
            int remaining = Math.Min(company.Jobs, affordable);
            for (int cohortIndex = 0; cohortIndex < _cohorts.Count && remaining > 0; cohortIndex++)
            {
                CohortRow cohort = _cohorts[cohortIndex];
                if (cohort.CountryId != company.CountryId || (company.SettlementId != 0 && cohort.SettlementId != company.SettlementId)) continue;
                long free = cohort.Population - cohort.Employed;
                int allocation = (int)Math.Min(remaining, Math.Min((long)int.MaxValue, free));
                if (allocation <= 0) continue;
                cohort.Employed = checked(cohort.Employed + allocation);
                cohort.Jobs = checked(cohort.Jobs + allocation);
                _cohorts[cohortIndex] = cohort;
                company.Employed = checked(company.Employed + allocation);
                remaining -= allocation;
                _ledger.Transfer(company.Account, cohort.Account, _rules.WagePerWorker.MulRatio(allocation, 1), TransferCategory.Wage);
            }

            if (company.RecipeId == 0)
            {
                Quantity workerCapacity = new(checked((long)company.Employed * Quantity.Scale));
                Quantity amount = company.Capacity < workerCapacity ? company.Capacity : workerCapacity;
                if (amount > Quantity.Zero) _ledger.Produce(company.Account, company.OutputGood, amount);
            }
            else
            {
                RecipeDefinition recipe = _rules.Recipes[company.RecipeId - 1];
                long batches = company.Capacity.Milli / recipe.OutputAmount.Milli;
                batches = Math.Min(batches, checked((long)company.Employed * Quantity.Scale / recipe.LabourPerBatch.Milli));
                foreach (RecipeInput input in recipe.Inputs) batches = Math.Min(batches, _ledger.Stock(company.Account, input.GoodId).Milli / input.Amount.Milli);
                if (batches > 0)
                {
                    foreach (RecipeInput input in recipe.Inputs) _ledger.Consume(company.Account, input.GoodId, input.Amount.MulRatio(batches, 1), GoodsReason.InputUse);
                    _ledger.Produce(company.Account, recipe.OutputGood, recipe.OutputAmount.MulRatio(batches, 1));
                }
            }
            _companies[companyIndex] = company;
        }
    }

    /// <summary>
    /// Clears each country's market in stable good/company/cohort order, then consumes purchased household needs.
    /// Prices use bounded integer adjustments; no random stabilizer or floating-point state is involved.
    /// </summary>
    internal void RunMarketsAndConsumption()
    {
        for (int marketIndex = 0; marketIndex < _markets.Count; marketIndex++)
        {
            MarketRow market = _markets[marketIndex];
            Array.Clear(market.Supply, 0, market.Supply.Length);
            Array.Clear(market.Demand, 0, market.Demand.Length);
            Array.Clear(market.Volume, 0, market.Volume.Length);

            for (int good = 1; good <= _rules.Goods.Length; good++)
            {
                int index = good - 1;
                Money price = market.Prices[index];
                Quantity supply = Quantity.Zero;
                for (int companyIndex = 0; companyIndex < _companies.Count; companyIndex++)
                {
                    CompanyRow company = _companies[companyIndex];
                    if (company.CountryId != market.CountryId || company.OutputGood != good) continue;
                    supply += _ledger.Stock(company.Account, good);
                }

                Quantity demand = Quantity.Zero;
                for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
                {
                    CohortRow cohort = _cohorts[cohortIndex];
                    if (cohort.CountryId != market.CountryId) continue;
                    demand += AffordableDemand(cohort, good, price);
                }

                market.Supply[index] = supply;
                market.Demand[index] = demand;
                Quantity remaining = supply;
                for (int companyIndex = 0; companyIndex < _companies.Count && remaining > Quantity.Zero; companyIndex++)
                {
                    CompanyRow company = _companies[companyIndex];
                    if (company.CountryId != market.CountryId || company.OutputGood != good) continue;
                    Quantity sellerStock = _ledger.Stock(company.Account, good);
                    while (sellerStock > Quantity.Zero && remaining > Quantity.Zero)
                    {
                        bool traded = false;
                        for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
                        {
                            CohortRow cohort = _cohorts[cohortIndex];
                            if (cohort.CountryId != market.CountryId) continue;
                            Quantity wanted = AffordableDemand(cohort, good, price);
                            Quantity amount = Min(sellerStock, remaining, wanted);
                            if (amount <= Quantity.Zero) continue;
                            Money cost = PriceFor(price, amount);
                            if (cost <= Money.Zero) continue;
                            _ledger.Move(company.Account, cohort.Account, good, amount);
                            _ledger.Transfer(cohort.Account, company.Account, cost, TransferCategory.Purchase);
                            sellerStock -= amount;
                            remaining -= amount;
                            market.Volume[index] += amount;
                            traded = true;
                            if (sellerStock <= Quantity.Zero || remaining <= Quantity.Zero) break;
                        }
                        if (!traded) break;
                    }
                }

                market.Prices[index] = NextPrice(price, _rules.Goods[index].BasePrice, supply, demand);
            }
            _markets[marketIndex] = market;
        }

        for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
        {
            CohortRow cohort = _cohorts[cohortIndex];
            CohortKindDefinition kind = _rules.CohortKinds[cohort.KindIndex];
            foreach (int good in kind.NeedGoods)
            {
                Quantity need = _rules.ConsumptionPerPerson.MulRatio(cohort.Population, 1);
                Quantity available = _ledger.Stock(cohort.Account, good);
                Quantity consumed = available < need ? available : need;
                if (consumed > Quantity.Zero) _ledger.Consume(cohort.Account, good, consumed, GoodsReason.Household);
            }
        }
    }

    private Quantity AffordableDemand(CohortRow cohort, int good, Money price)
    {
        CohortKindDefinition kind = _rules.CohortKinds[cohort.KindIndex];
        bool needsGood = false;
        foreach (int need in kind.NeedGoods)
        {
            if (need == good) { needsGood = true; break; }
        }
        if (!needsGood || price <= Money.Zero) return Quantity.Zero;
        Quantity desired = _rules.ConsumptionPerPerson.MulRatio(cohort.Population, 1);
        Money cash = _ledger.Balance(cohort.Account);
        Quantity affordable = new Quantity(checked((long)((Int128)cash.Milli * Quantity.Scale / price.Milli)));
        return desired < affordable ? desired : affordable;
    }

    private static Quantity Min(Quantity first, Quantity second, Quantity third)
    {
        Quantity result = first < second ? first : second;
        return result < third ? result : third;
    }

    private static Money PriceFor(Money price, Quantity amount) => price.MulRatio(amount.Milli, Quantity.Scale);

    private Money NextPrice(Money current, Money basePrice, Quantity supply, Quantity demand)
    {
        if (supply <= Quantity.Zero && demand <= Quantity.Zero) return current;
        Quantity denominator = supply > demand ? supply : demand;
        if (denominator <= Quantity.Zero) denominator = Quantity.FromUnits(1);
        Quantity imbalance = demand - supply;
        long adjustment = (long)((Int128)_rules.PriceStepPermille * imbalance.Milli / denominator.Milli);
        adjustment = Math.Clamp(adjustment, -_rules.PriceChangeLimitPermille, _rules.PriceChangeLimitPermille);
        Money next = current.MulRatio(1000 + adjustment, 1000);
        Money floor = basePrice.MulRatio(_rules.PriceFloorPermille, 1000);
        Money ceiling = basePrice.MulRatio(_rules.PriceCeilingPermille, 1000);
        if (next < floor) return floor;
        if (next > ceiling) return ceiling;
        return next;
    }

    internal EconomyFlowSnapshot Flows()
    {
        var produced = new Quantity[_rules.Goods.Length];
        var consumed = new Quantity[_rules.Goods.Length];
        Money wages = Money.Zero;
        foreach (LedgerEntry entry in _ledger.Entries)
        {
            if (entry.Kind == EntryKind.Produce) produced[entry.Good - 1] += entry.Quantity;
            else if (entry.Kind == EntryKind.Consume) consumed[entry.Good - 1] += entry.Quantity;
            else if (entry.Kind == EntryKind.Transfer && entry.Category == (int)TransferCategory.Wage) wages += entry.Money;
        }
        return new EconomyFlowSnapshot(ImmutableArray.CreateRange(produced), ImmutableArray.CreateRange(consumed), wages);
    }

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
        var stockTotals = ImmutableArray.CreateBuilder<Quantity>(_rules.Goods.Length);
        for (int good = 1; good <= _rules.Goods.Length; good++) stockTotals.Add(_ledger.TotalStock(good));
        return new EconomySnapshot(cohorts.MoveToImmutable(), companies.MoveToImmutable(), markets.MoveToImmutable(), _initialMoney, initialStocks, stockTotals.MoveToImmutable());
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
