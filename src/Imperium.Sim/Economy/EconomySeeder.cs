using System;
using Imperium.Core.Numerics;
using Imperium.Core.Random;
using Imperium.Sim.World;

namespace Imperium.Sim.Economy;

/// <summary>Builds the complete C2 economic initial state through explicit Ledger postings.</summary>
internal static class EconomySeeder
{
    internal static EconomyState Seed(ulong seed, WorldInfo world, EconomicRules rules, Ledger ledger, int countryCount)
    {
        rules.Validate(world);
        var initialStocks = new Quantity[rules.Goods.Length];
        var state = new EconomyState(rules, ledger, initialStocks, Money.Zero);
        SeedCohorts(world, rules, ledger, state);
        SeedExtractors(seed, world, rules, ledger, state, initialStocks);
        SeedProcessors(seed, world, rules, ledger, state, countryCount);
        SeedOwnership(rules, state);
        for (int country = 1; country <= countryCount; country++) state.AddMarket(new EconomyState.MarketRow(country, rules));
        state.CompleteSeed(ledger.TotalMoney(), initialStocks);
        if (!ledger.Verify().IsEmpty) throw new InvalidOperationException("Economic seed violates ledger invariants");
        return state;
    }

    private static void SeedCohorts(WorldInfo world, EconomicRules rules, Ledger ledger, EconomyState state)
    {
        int cohortId = 0;
        foreach (SettlementInfo settlement in world.Settlements)
        {
            int country = world.Provinces[settlement.Province - 1].Owner;
            var weights = new long[rules.CohortKinds.Length];
            for (int i = 0; i < weights.Length; i++) weights[i] = rules.CohortKinds[i].PopulationWeightPermille;
            var populations = new long[weights.Length];
            Imperium.Core.Numerics.Apportion.Split(settlement.Population, weights, populations);
            for (int kind = 0; kind < populations.Length; kind++)
            {
                cohortId = checked(cohortId + 1);
                var account = new AccountRef(AccountKind.Cohort, cohortId);
                ledger.Open(account);
                Money cash = new(checked(populations[kind] * rules.CohortKinds[kind].InitialCashPerPerson.Milli));
                if (cash > Money.Zero) ledger.Mint(account, cash, MintCategory.InitialEndowment);
                state.AddCohort(new CohortRow
                {
                    Id = cohortId,
                    SettlementId = settlement.Id,
                    CountryId = country,
                    KindIndex = kind,
                    Population = populations[kind],
                    Employed = 0,
                    Jobs = 0,
                    Account = account,
                    NeedSatisfaction = 1000,
                });
            }
        }
    }

    private static void SeedOwnership(EconomicRules rules, EconomyState state)
    {
        if (rules.Ownership.Initial == InitialOwnership.Allocated)
        {
            SeedAllocatedOwnership(rules, state);
            return;
        }
        if (rules.Ownership.Initial != InitialOwnership.CohortOfKind) return;
        foreach (CompanyRow company in state.CompanyRows)
        {
            int owner = -1;
            foreach (CohortRow cohort in state.CohortRows)
            {
                if (cohort.CountryId != company.CountryId || cohort.KindIndex != rules.Ownership.OwnerCohortKind) continue;
                if (cohort.SettlementId == company.SettlementId) { owner = cohort.Id; break; }
                if (owner < 0) owner = cohort.Id;
            }
            if (owner >= 0) state.AddStake(new StakeRow { CompanyId = company.Id, Owner = new AccountRef(AccountKind.Cohort, owner), SharePermille = 1000 });
        }
    }

    private static void SeedAllocatedOwnership(EconomicRules rules, EconomyState state)
    {
        foreach (CompanyRow company in state.CompanyRows)
        {
            var stakes = new System.Collections.Generic.Dictionary<AccountRef, int>();
            foreach (OwnerShareRule rule in rules.Ownership.Allocation)
            {
                var pool = new System.Collections.Generic.List<int>();
                foreach (CohortRow cohort in state.CohortRows)
                {
                    if (cohort.CountryId == company.CountryId && cohort.KindIndex == rule.CohortKind) pool.Add(cohort.Id);
                }
                if (rule.Pool > 0 && pool.Count > rule.Pool) pool.RemoveRange(rule.Pool, pool.Count - rule.Pool);
                if (pool.Count == 0) continue;
                int holders = Math.Min(rule.Holders, pool.Count);
                var parts = new long[holders];
                var weights = new long[holders];
                Array.Fill(weights, 1L);
                Imperium.Core.Numerics.Apportion.Split(rule.SharePermille, weights, parts);
                for (int i = 0; i < holders; i++)
                {
                    if (parts[i] == 0) continue;
                    var owner = new AccountRef(AccountKind.Cohort, pool[(company.Id + i) % pool.Count]);
                    stakes.TryGetValue(owner, out int held);
                    stakes[owner] = held + (int)parts[i];
                }
            }
            var owners = new System.Collections.Generic.List<AccountRef>(stakes.Keys);
            owners.Sort();
            foreach (AccountRef owner in owners) state.AddStake(new StakeRow { CompanyId = company.Id, Owner = owner, SharePermille = stakes[owner] });
        }
    }

    private static void SeedExtractors(ulong seed, WorldInfo world, EconomicRules rules, Ledger ledger, EconomyState state, Quantity[] initialStocks)
    {
        int companyId = 0;
        foreach (ProvinceInfo province in world.Provinces)
        {
            foreach (DepositInfo deposit in province.Deposits)
            {
                companyId = checked(companyId + 1);
                int settlement = SettlementForProvince(world, province.Id);
                var account = new AccountRef(AccountKind.Company, companyId);
                ledger.Open(account);
                MintCompanyCash(seed, companyId, rules, ledger, account);
                Quantity stock = rules.RawInitialStockPerRichness.MulRatio(deposit.Richness, 1);
                ledger.Produce(account, deposit.GoodId, stock);
                initialStocks[deposit.GoodId - 1] += stock;
                state.AddCompany(new CompanyRow
                {
                    Id = companyId,
                    SettlementId = settlement,
                    CountryId = province.Owner,
                    RecipeId = 0,
                    OutputGood = deposit.GoodId,
                    Capacity = rules.RawCapacityPerRichness.MulRatio(deposit.Richness, 1),
                    Employed = 0,
                    Jobs = checked(deposit.Richness * rules.RawJobsPerRichness),
                    Account = account,
                    TargetJobs = checked(deposit.Richness * rules.RawJobsPerRichness),
                });
            }
        }
    }

    private static void SeedProcessors(ulong seed, WorldInfo world, EconomicRules rules, Ledger ledger, EconomyState state, int countryCount)
    {
        int companyId = state.CompanyRows.Count;
        for (int country = 1; country <= countryCount; country++)
        {
            int settlement = FirstSettlement(world, country);
            long countryPopulation = 0;
            foreach (CohortRow cohort in state.CohortRows)
            {
                if (cohort.CountryId == country) countryPopulation += cohort.Population;
            }
            int processorJobs = (int)Math.Max(rules.RawJobsPerRichness, countryPopulation * rules.ProcessorJobsPermille / 1000);
            foreach (RecipeDefinition recipe in rules.Recipes)
            {
                companyId = checked(companyId + 1);
                var account = new AccountRef(AccountKind.Company, companyId);
                ledger.Open(account);
                MintCompanyCash(seed, companyId, rules, ledger, account);
                state.AddCompany(new CompanyRow
                {
                    Id = companyId,
                    SettlementId = settlement,
                    CountryId = country,
                    RecipeId = recipe.Id,
                    OutputGood = recipe.OutputGood,
                    Capacity = Quantity.FromUnits(processorJobs),
                    Employed = 0,
                    Jobs = processorJobs,
                    Account = account,
                    TargetJobs = processorJobs,
                });
                foreach (RecipeInput input in recipe.Inputs)
                {
                    for (int sourceIndex = 0; sourceIndex < state.CompanyRows.Count - 1; sourceIndex++)
                    {
                        CompanyRow source = state.Company(sourceIndex);
                        if (source.CountryId != country || source.OutputGood != input.GoodId || ledger.Stock(source.Account, input.GoodId) < input.Amount) continue;
                        ledger.Move(source.Account, account, input.GoodId, input.Amount);
                        break;
                    }
                }
            }
        }
    }

    private static void MintCompanyCash(ulong seed, int companyId, EconomicRules rules, Ledger ledger, AccountRef account)
    {
        Rng rng = Rng.Derive(seed, SystemIds.EconomySeed, 0, (uint)companyId);
        Money cash = rules.CompanyInitialCash + Money.FromUnits(rng.NextInt(3));
        if (cash > Money.Zero) ledger.Mint(account, cash, MintCategory.InitialEndowment);
    }

    private static int FirstSettlement(WorldInfo world, int country)
    {
        foreach (SettlementInfo settlement in world.Settlements)
        {
            if (world.Provinces[settlement.Province - 1].Owner == country) return settlement.Id;
        }
        return 0;
    }

    private static int SettlementForProvince(WorldInfo world, int provinceId)
    {
        ProvinceInfo province = world.Provinces[provinceId - 1];
        if (!province.Settlements.IsEmpty) return province.Settlements[0];

        int[] distance = new int[world.Provinces.Length + 1];
        Array.Fill(distance, -1);
        int[] queue = new int[world.Provinces.Length];
        int head = 0;
        int tail = 0;
        queue[tail++] = provinceId;
        distance[provinceId] = 0;
        while (head < tail)
        {
            int current = queue[head++];
            ProvinceInfo candidate = world.Provinces[current - 1];
            if (candidate.Owner == province.Owner && !candidate.Settlements.IsEmpty) return candidate.Settlements[0];
            foreach (int next in candidate.Neighbours)
            {
                if (distance[next] >= 0) continue;
                distance[next] = distance[current] + 1;
                queue[tail++] = next;
            }
        }
        return 0;
    }
}
