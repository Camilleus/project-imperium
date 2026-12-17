using System;
using System.Collections.Generic;
using Imperium.Core.Numerics;

namespace Imperium.Sim.Economy;

internal sealed partial class EconomyState
{
    /// <summary>
    /// Labour and production. Wages are taxed at the country's rate as they are paid. Each firm first adjusts its target headcount from unsold stock, then hires from the whole country's cohorts within their
    /// working population and what its cash can pay, and finally produces from the labour and inputs it actually has.
    /// </summary>
    internal void RunProduction(ReadOnlySpan<int> taxBasisPoints)
    {
        LabourRules labour = _rules.Labour;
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
            company.TargetJobs = AdjustTarget(company, labour);

            int desired = Math.Min(company.TargetJobs, UsefulJobs(company));
            if (company.RecipeId != 0)
            {
                RecipeDefinition recipe = _rules.Recipes[company.RecipeId - 1];
                long batches = long.MaxValue;
                foreach (RecipeInput input in recipe.Inputs) batches = Math.Min(batches, _ledger.Stock(company.Account, input.GoodId).Milli / input.Amount.Milli);
                long byInputs = batches == long.MaxValue ? desired : (long)((Int128)batches * recipe.LabourPerBatch.Milli / Quantity.Scale);
                desired = (int)Math.Min(desired, byInputs);
            }

            Money wageRate = WageRate(company);
            Money wageBill = wageRate.MulRatio(desired, 1);
            Money shortfall = wageBill - _ledger.Balance(company.Account);
            if (shortfall > Money.Zero) Recapitalize(company, shortfall);
            int affordable = wageRate <= Money.Zero ? desired : (int)Math.Min(int.MaxValue, _ledger.Balance(company.Account).Milli / wageRate.Milli);
            int remaining = Math.Min(desired, affordable);
            var eligible = new List<int>();
            var freeWorkers = new List<long>();
            long totalFree = 0;
            for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
            {
                CohortRow cohort = _cohorts[cohortIndex];
                if (cohort.CountryId != company.CountryId) continue;
                long free = Workforce(cohort) - cohort.Employed;
                if (free <= 0) continue;
                eligible.Add(cohortIndex);
                freeWorkers.Add(free);
                totalFree += free;
            }

            if (remaining > 0 && eligible.Count > 0)
            {
                var shares = new long[eligible.Count];
                Apportion.Split(Math.Min(remaining, totalFree), freeWorkers.ToArray(), shares);
                for (int i = 0; i < shares.Length; i++)
                {
                    int allocation = (int)Math.Min(shares[i], freeWorkers[i]);
                    if (allocation <= 0) continue;
                    CohortRow cohort = _cohorts[eligible[i]];
                    cohort.Employed = checked(cohort.Employed + allocation);
                    cohort.Jobs = checked(cohort.Jobs + allocation);
                    _cohorts[eligible[i]] = cohort;
                    company.Employed = checked(company.Employed + allocation);
                    Money wage = wageRate.MulRatio(allocation, 1);
                    _ledger.Transfer(company.Account, cohort.Account, wage, TransferCategory.Wage);
                    Money tax = wage.MulRatio(taxBasisPoints[company.CountryId], 10_000);
                    if (tax > Money.Zero) _ledger.Transfer(cohort.Account, new AccountRef(AccountKind.Treasury, company.CountryId), tax, TransferCategory.Tax);
                }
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
    /// A worker is paid a fixed share of the value they add at today's market prices, never less than the minimum wage.
    /// Wages therefore move with prices and a firm cannot be structurally unprofitable per worker.
    /// </summary>
    internal Money WageRate(CompanyRow company)
    {
        MarketRow market = _markets[company.CountryId - 1];
        Money output = market.Prices[company.OutputGood - 1];
        Money value;
        if (company.RecipeId == 0)
        {
            value = output;
        }
        else
        {
            RecipeDefinition recipe = _rules.Recipes[company.RecipeId - 1];
            Money gross = output.MulRatio(recipe.OutputAmount.Milli, recipe.LabourPerBatch.Milli);
            Money inputs = Money.Zero;
            foreach (RecipeInput input in recipe.Inputs) inputs += market.Prices[input.GoodId - 1].MulRatio(input.Amount.Milli, recipe.LabourPerBatch.Milli);
            Money added = gross - inputs;
            Money floor = gross.MulRatio(1, 4);
            value = added > floor ? added : floor;
        }
        Money wage = value.MulRatio(_rules.Labour.WageSharePermille, 1000);
        return wage > _rules.WagePerWorker ? wage : _rules.WagePerWorker;
    }

    /// <summary>The most workers whose labour can still become output: more would be paid for idle hands. Equals the plant's capacity expressed in worker-days.</summary>
    private int UsefulJobs(CompanyRow company)
    {
        if (company.RecipeId == 0) return (int)Math.Min(int.MaxValue, company.Capacity.Milli / Quantity.Scale);
        RecipeDefinition recipe = _rules.Recipes[company.RecipeId - 1];
        long batches = company.Capacity.Milli / recipe.OutputAmount.Milli;
        return (int)Int128.Min(int.MaxValue, (Int128)batches * recipe.LabourPerBatch.Milli / Quantity.Scale);
    }

    private long Workforce(CohortRow cohort) => cohort.Population * _rules.Labour.WorkforcePermille / 1000;

    private int AdjustTarget(CompanyRow company, LabourRules labour)
    {
        int step = Math.Max(1, (int)((long)company.Jobs * labour.JobStepPermille / 1000));
        Quantity stock = _ledger.Stock(company.Account, company.OutputGood);
        Quantity high = company.SalesAvg.MulRatio(labour.HighCoverDays, 1);
        Quantity low = company.SalesAvg.MulRatio(labour.LowCoverDays, 1);
        if (stock > high) return Math.Max(0, company.TargetJobs - step);
        if (stock < low || company.SalesAvg == Quantity.Zero && stock == Quantity.Zero) return Math.Min(company.Jobs, company.TargetJobs + step);
        return company.TargetJobs;
    }

    /// <summary>
    /// Clears each country's market good by good. Supply is the stock of that good's producers; demand comes from households and from firms buying recipe inputs.
    /// Matched volume is split pro rata on both sides with <see cref="Apportion"/>, so no buyer or seller is favoured by list position.
    /// </summary>
    internal void RunMarketsAndConsumption(ReadOnlySpan<int> purchaseBudgetPermille, ReadOnlySpan<int> purchaseGoodsMask)
    {
        for (int i = 0; i < _companies.Count; i++)
        {
            CompanyRow company = _companies[i];
            company.Sold = Quantity.Zero;
            _companies[i] = company;
        }

        var budgets = new Money[_cohorts.Count];
        for (int i = 0; i < _cohorts.Count; i++)
        {
            int needs = _rules.CohortKinds[_cohorts[i].KindIndex].NeedGoods.Length;
            budgets[i] = needs == 0 ? Money.Zero : new Money(_ledger.Balance(_cohorts[i].Account).Milli / needs);
        }

        for (int marketIndex = 0; marketIndex < _markets.Count; marketIndex++)
        {
            MarketRow market = _markets[marketIndex];
            Array.Clear(market.Supply, 0, market.Supply.Length);
            Array.Clear(market.Demand, 0, market.Demand.Length);
            Array.Clear(market.Volume, 0, market.Volume.Length);
            Array.Clear(market.GovOrdered, 0, market.GovOrdered.Length);
            Array.Clear(market.GovFunded, 0, market.GovFunded.Length);
            Array.Clear(market.GovBought, 0, market.GovBought.Length);
            Quantity[] funded = PlanPurchases(market, budgets, purchaseBudgetPermille[market.CountryId], purchaseGoodsMask[market.CountryId]);
            for (int good = 1; good <= _rules.Goods.Length; good++) ClearGood(market, good, budgets, funded[good - 1]);
            DeliverPublicPurchases(market);
            _markets[marketIndex] = market;
        }

        for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
        {
            CohortRow cohort = _cohorts[cohortIndex];
            CohortKindDefinition kind = _rules.CohortKinds[cohort.KindIndex];
            Quantity need = _rules.ConsumptionPerPerson.MulRatio(cohort.Population, 1);
            long satisfied = 0;
            foreach (int good in kind.NeedGoods)
            {
                Quantity available = _ledger.Stock(cohort.Account, good);
                Quantity consumed = available < need ? available : need;
                if (consumed > Quantity.Zero) _ledger.Consume(cohort.Account, good, consumed, GoodsReason.Household);
                if (need > Quantity.Zero) satisfied += (long)((Int128)consumed.Milli * 1000 / need.Milli);
            }
            int instant = kind.NeedGoods.Length == 0 || need <= Quantity.Zero ? 1000 : (int)(satisfied / kind.NeedGoods.Length);
            int smoothing = _rules.Demography.SatisfactionSmoothingPermille;
            cohort.NeedSatisfaction = Math.Clamp(cohort.NeedSatisfaction + (instant - cohort.NeedSatisfaction) * smoothing / 1000, 0, 1000);
            _cohorts[cohortIndex] = cohort;
        }

        for (int i = 0; i < _companies.Count; i++)
        {
            CompanyRow company = _companies[i];
            long days = _rules.Labour.SalesSmoothingDays;
            company.SalesAvg = new Quantity(company.SalesAvg.Milli + (company.Sold.Milli - company.SalesAvg.Milli) / days);
            _companies[i] = company;
        }
    }

    private readonly struct Buyer
    {
        internal Buyer(bool isCompany, int index, AccountRef account, Quantity wanted)
        {
            IsCompany = isCompany;
            Index = index;
            Account = account;
            Wanted = wanted;
        }

        internal bool IsCompany { get; }

        internal int Index { get; }

        internal AccountRef Account { get; }

        internal Quantity Wanted { get; }
    }

    /// <summary>
    /// The treasury's orders for one day. For each good the policy allows, the order is what households of the country still lack after their own budget-limited purchases and
    /// after goods the treasury already holds. The daily budget is a thirtieth of the policy share of the treasury balance; when the orders cost more, it is split across goods
    /// in proportion to order value. Returns the quantity of each good the treasury is allowed to buy.
    /// </summary>
    private Quantity[] PlanPurchases(MarketRow market, Money[] budgets, int budgetPermille, int goodsMask)
    {
        int goodCount = _rules.Goods.Length;
        var funded = new Quantity[goodCount];
        if (budgetPermille <= 0 || goodsMask == 0) return funded;
        var treasury = new AccountRef(AccountKind.Treasury, market.CountryId);
        Money daily = _ledger.Balance(treasury).MulRatio(budgetPermille, 1000L * Imperium.Core.Time.GameDate.DaysPerMonth);
        var values = new long[goodCount];
        long total = 0;
        for (int good = 1; good <= goodCount; good++)
        {
            if ((goodsMask >> (good - 1) & 1) == 0) continue;
            Money price = market.Prices[good - 1];
            if (price <= Money.Zero) continue;
            Quantity unmet = Quantity.Zero;
            Quantity bySelf = Quantity.Zero;
            for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
            {
                CohortRow cohort = _cohorts[cohortIndex];
                if (cohort.CountryId != market.CountryId || cohort.Population <= 0 || !Needs(cohort, good)) continue;
                Quantity lacking = _rules.ConsumptionPerPerson.MulRatio(cohort.Population, 1) - _ledger.Stock(cohort.Account, good);
                if (lacking > Quantity.Zero) unmet += lacking;
                bySelf += HouseholdDemand(cohort, good, price, budgets[cohortIndex]);
            }
            Quantity order = unmet - bySelf - _ledger.Stock(treasury, good);
            if (order <= Quantity.Zero) continue;
            market.GovOrdered[good - 1] = order;
            values[good - 1] = PriceFor(price, order).Milli;
            total += values[good - 1];
        }

        if (total <= 0) return funded;
        if (total <= daily.Milli)
        {
            for (int i = 0; i < goodCount; i++) funded[i] = market.GovOrdered[i];
        }
        else
        {
            var shares = new long[goodCount];
            Apportion.Split(daily.Milli, values, shares);
            for (int i = 0; i < goodCount; i++)
            {
                if (values[i] <= 0) continue;
                Quantity affordable = new(checked((long)((Int128)shares[i] * Quantity.Scale / market.Prices[i].Milli)));
                funded[i] = affordable < market.GovOrdered[i] ? affordable : market.GovOrdered[i];
            }
        }
        for (int i = 0; i < goodCount; i++) market.GovFunded[i] = funded[i];
        return funded;
    }

    private bool Needs(CohortRow cohort, int good)
    {
        foreach (int need in _rules.CohortKinds[cohort.KindIndex].NeedGoods)
        {
            if (need == good) return true;
        }
        return false;
    }

    /// <summary>Goods the treasury holds after clearing go to the country's households in proportion to what each cohort still lacks, never more. They are then consumed like any other household stock.</summary>
    private void DeliverPublicPurchases(MarketRow market)
    {
        var treasury = new AccountRef(AccountKind.Treasury, market.CountryId);
        for (int good = 1; good <= _rules.Goods.Length; good++)
        {
            Quantity held = _ledger.Stock(treasury, good);
            if (held <= Quantity.Zero) continue;
            var recipients = new List<int>();
            var lacking = new List<long>();
            long totalLacking = 0;
            for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
            {
                CohortRow cohort = _cohorts[cohortIndex];
                if (cohort.CountryId != market.CountryId || cohort.Population <= 0 || !Needs(cohort, good)) continue;
                long gap = (_rules.ConsumptionPerPerson.MulRatio(cohort.Population, 1) - _ledger.Stock(cohort.Account, good)).Milli;
                if (gap <= 0) continue;
                recipients.Add(cohortIndex);
                lacking.Add(gap);
                totalLacking += gap;
            }
            long give = Math.Min(held.Milli, totalLacking);
            if (give <= 0) continue;
            var shares = new long[recipients.Count];
            Apportion.Split(give, lacking.ToArray(), shares);
            for (int i = 0; i < shares.Length; i++)
            {
                long part = Math.Min(shares[i], lacking[i]);
                if (part > 0) _ledger.Move(treasury, _cohorts[recipients[i]].Account, good, new Quantity(part));
            }
        }
    }

    /// <summary>Goods a government may buy: those at least one household segment needs, as a bit mask over good ids.</summary>
    internal static int ProcurableGoodsMask(EconomicRules rules) => EconomyProcurement.Mask(rules);

    private void ClearGood(MarketRow market, int good, Money[] budgets, Quantity treasuryOrder)
    {
        int index = good - 1;
        Money price = market.Prices[index];
        var sellers = new List<int>();
        var buyers = new List<Buyer>();
        Quantity supply = Quantity.Zero;
        for (int companyIndex = 0; companyIndex < _companies.Count; companyIndex++)
        {
            CompanyRow company = _companies[companyIndex];
            if (company.CountryId != market.CountryId) continue;
            if (company.OutputGood == good)
            {
                Quantity stock = _ledger.Stock(company.Account, good);
                if (stock > Quantity.Zero)
                {
                    sellers.Add(companyIndex);
                    supply += stock;
                }
            }
            Quantity wantedInput = InputDemand(company, good, price, market);
            if (wantedInput > Quantity.Zero) buyers.Add(new Buyer(true, companyIndex, company.Account, wantedInput));
        }

        for (int cohortIndex = 0; cohortIndex < _cohorts.Count; cohortIndex++)
        {
            CohortRow cohort = _cohorts[cohortIndex];
            if (cohort.CountryId != market.CountryId) continue;
            Quantity wanted = HouseholdDemand(cohort, good, price, budgets[cohortIndex]);
            if (wanted > Quantity.Zero) buyers.Add(new Buyer(false, cohortIndex, cohort.Account, wanted));
        }

        if (treasuryOrder > Quantity.Zero) buyers.Add(new Buyer(false, -1, new AccountRef(AccountKind.Treasury, market.CountryId), treasuryOrder));
        Quantity demand = Quantity.Zero;
        foreach (Buyer buyer in buyers) demand += buyer.Wanted;
        market.Supply[index] = supply;
        market.Demand[index] = demand;

        Quantity volume = supply < demand ? supply : demand;
        if (volume > Quantity.Zero && price > Money.Zero)
        {
            var buyerWeights = new long[buyers.Count];
            for (int i = 0; i < buyerWeights.Length; i++) buyerWeights[i] = buyers[i].Wanted.Milli;
            var buyerShares = new long[buyers.Count];
            Apportion.Split(volume.Milli, buyerWeights, buyerShares);
            var sellerWeights = new long[sellers.Count];
            for (int i = 0; i < sellerWeights.Length; i++) sellerWeights[i] = _ledger.Stock(_companies[sellers[i]].Account, good).Milli;
            var sellerShares = new long[sellers.Count];
            Apportion.Split(volume.Milli, sellerWeights, sellerShares);

            int s = 0;
            for (int b = 0; b < buyers.Count; b++)
            {
                long left = buyerShares[b];
                while (left > 0 && s < sellers.Count)
                {
                    long take = Math.Min(left, sellerShares[s]);
                    if (take > 0)
                    {
                        CompanyRow seller = _companies[sellers[s]];
                        var amount = new Quantity(take);
                        bool government = buyers[b].Account.Kind == AccountKind.Treasury;
                        if (government)
                        {
                            Money balance = _ledger.Balance(buyers[b].Account);
                            if (PriceFor(price, amount) > balance) amount = new Quantity(checked((long)((Int128)balance.Milli * Quantity.Scale / price.Milli)));
                        }
                        Money cost = PriceFor(price, amount);
                        if (cost > Money.Zero && seller.Account != buyers[b].Account)
                        {
                            _ledger.Move(seller.Account, buyers[b].Account, good, amount);
                            _ledger.Transfer(buyers[b].Account, seller.Account, cost, government ? TransferCategory.GovernmentPurchase : TransferCategory.Purchase);
                            if (government) market.GovBought[index] += amount;
                            seller.Sold += amount;
                            _companies[sellers[s]] = seller;
                            market.Volume[index] += amount;
                        }
                        sellerShares[s] -= take;
                        left -= take;
                    }
                    if (sellerShares[s] == 0) s++;
                }
            }
        }

        market.Prices[index] = NextPrice(price, _rules.Goods[index].BasePrice, supply, demand);
    }

    /// <summary>
    /// A processor plans as many batches as its target headcount, its cash and current prices allow, and asks for the inputs those batches still lack.
    /// The wage bill is funded separately (by owners), so inputs may use all the firm's own cash.
    /// </summary>
    private Quantity InputDemand(CompanyRow company, int good, Money price, MarketRow market)
    {
        if (company.RecipeId == 0 || price <= Money.Zero) return Quantity.Zero;
        RecipeDefinition recipe = _rules.Recipes[company.RecipeId - 1];
        RecipeInput? wanted = null;
        Money inputCost = Money.Zero;
        foreach (RecipeInput input in recipe.Inputs)
        {
            if (input.GoodId == good) wanted = input;
            inputCost += market.Prices[input.GoodId - 1].MulRatio(input.Amount.Milli, Quantity.Scale);
        }
        if (wanted is not { } required) return Quantity.Zero;
        long targetBatches = (long)((Int128)company.TargetJobs * Quantity.Scale / recipe.LabourPerBatch.Milli);
        long cashBatches = inputCost > Money.Zero ? _ledger.Balance(company.Account).Milli / inputCost.Milli : targetBatches;
        long batches = Math.Min(targetBatches, cashBatches);
        Quantity needed = required.Amount.MulRatio(batches, 1);
        Quantity missing = needed - _ledger.Stock(company.Account, good);
        if (missing <= Quantity.Zero) return Quantity.Zero;
        Quantity affordable = new(checked((long)((Int128)_ledger.Balance(company.Account).Milli * Quantity.Scale / price.Milli)));
        return missing < affordable ? missing : affordable;
    }

    private Quantity HouseholdDemand(CohortRow cohort, int good, Money price, Money budget)
    {
        CohortKindDefinition kind = _rules.CohortKinds[cohort.KindIndex];
        bool needsGood = false;
        foreach (int need in kind.NeedGoods)
        {
            if (need == good) { needsGood = true; break; }
        }
        if (!needsGood || price <= Money.Zero) return Quantity.Zero;
        Quantity desired = _rules.ConsumptionPerPerson.MulRatio(cohort.Population, 1) - _ledger.Stock(cohort.Account, good);
        if (desired <= Quantity.Zero) return Quantity.Zero;
        Money cash = _ledger.Balance(cohort.Account);
        Money spendable = budget < cash ? budget : cash;
        Quantity affordable = new Quantity(checked((long)((Int128)spendable.Milli * Quantity.Scale / price.Milli)));
        return desired < affordable ? desired : affordable;
    }

    private static Money PriceFor(Money price, Quantity amount) => price.MulRatio(amount.Milli, Quantity.Scale);

    private Money NextPrice(Money current, Money basePrice, Quantity supply, Quantity demand)
    {
        if (supply <= Quantity.Zero && demand <= Quantity.Zero) return current;
        Quantity cover = new(supply.Milli / _rules.PriceTargetCoverDays);
        Quantity denominator = cover > demand ? cover : demand;
        if (denominator <= Quantity.Zero) denominator = Quantity.FromUnits(1);
        Quantity imbalance = demand - cover;
        long adjustment = (long)((Int128)_rules.PriceStepPermille * imbalance.Milli / denominator.Milli);
        adjustment = Math.Clamp(adjustment, -_rules.PriceChangeLimitPermille, _rules.PriceChangeLimitPermille);
        Money next = current.MulRatio(1000 + adjustment, 1000);
        Money floor = basePrice.MulRatio(_rules.PriceFloorPermille, 1000);
        Money ceiling = basePrice.MulRatio(_rules.PriceCeilingPermille, 1000);
        if (next < floor) return floor;
        if (next > ceiling) return ceiling;
        return next;
    }
}

/// <summary>Which goods a treasury may buy.</summary>
public static class EconomyProcurement
{
    public static int Mask(EconomicRules rules)
    {
        System.ArgumentNullException.ThrowIfNull(rules);
        int mask = 0;
        foreach (CohortKindDefinition kind in rules.CohortKinds)
        {
            foreach (int good in kind.NeedGoods) mask |= 1 << (good - 1);
        }
        return mask;
    }
}
