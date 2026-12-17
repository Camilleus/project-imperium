using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Experiments;

/// <summary>Ordered name/value row.</summary>
internal sealed class Row
{
    internal readonly List<string> Names = new();
    internal readonly List<double> Values = new();

    internal void Add(string name, double value)
    {
        Names.Add(name);
        Values.Add(value);
    }

    internal double this[string name] => Values[Names.IndexOf(name)];
}

internal sealed class SeedResult
{
    internal Row Summary { get; } = new();
    internal List<Row> Goods { get; } = new();
    internal List<Row> Countries { get; } = new();
}

internal sealed record RunOptions(string Variant, int Years, int CountryCount, bool Shock, int ShockYear, int ShockYears);

internal static class Runner
{
    private const int Month = 30;
    private const int Year = 360;

    internal static SeedResult Run(ulong seed, RunOptions options, Func<EconomicRules, EconomicRules> variant)
    {
        EconomicRules economyRules = variant(HistoricalRuleset.Economy);
        ImmutableArray<int> players = Enumerable.Range(1, options.CountryCount).ToImmutableArray();
        Simulation sim = Simulation.Create(new WorldParams(seed, options.CountryCount, players, Ruleset.HistoricalM1 with { Economy = economyRules, Rules = Variants.ApplyPolicy(Ruleset.HistoricalM1.Rules, options.Variant.Split('@')[0]) }));
        EconomicRules rules = sim.Ruleset.Economy!;
        int goodCount = rules.Goods.Length;
        int kinds = rules.CohortKinds.Length;
        int countries = options.CountryCount;
        int totalTicks = options.Years * Year;
        int lateStart = totalTicks / 2;

        EconomySnapshot start = sim.Economy;
        long startPopulation = start.Population;
        long startMoney = start.InitialMoney.Milli;
        Money startTreasury = SumTreasury(sim);
        ImmutableArray<CompanySnapshot> startCompanies = start.Companies;
        var rawPresent = new bool[countries + 1, goodCount + 1];
        foreach (CompanySnapshot c in startCompanies)
        {
            if (c.RecipeId == 0) rawPresent[c.CountryId, c.OutputGood] = true;
        }

        PurchasePolicy? purchasePolicy = Variants.PurchasePolicyOf(options.Variant.Split('@')[0], economyRules);
        var late = new Acc();
        var early = new Acc();
        long violations = 0;
        double minPopRatio = 1;
        double minTreasury = startTreasury.Milli;
        Money minted0 = sim.Audit.Minted;
        bool mintDrift = false;
        var cohortIncome = new double[start.Cohorts.Length];
        var cohortPop = new double[start.Cohorts.Length];
        var kindIncome = new double[kinds];
        var kindPopDays = new double[kinds];
        var divByRecipient = new double[kinds + 1];
        var wageByKind = new double[kinds];
        double treasuryInjected = 0, taxTotal = 0, spendTotal = 0, capInjTotal = 0, purchaseHouseholds = 0;
        var goodAcc = new GoodAcc[countries + 1, goodCount + 1];
        for (int c = 0; c <= countries; c++)
        {
            for (int g = 0; g <= goodCount; g++) goodAcc[c, g] = new GoodAcc();
        }
        var countryAcc = new CountryAcc[countries + 1];
        for (int c = 0; c <= countries; c++) countryAcc[c] = new CountryAcc();
        double lateDays = 0;

        for (int tick = 1; tick <= totalTicks; tick++)
        {
            var inputs = new List<SimInput>();
            if (tick == 1 && purchasePolicy is not null)
            {
                for (int c = 1; c <= countries; c++)
                {
                    inputs.Add(new SetGovernmentPurchasesCommand(c, c, purchasePolicy.BudgetPermille, purchasePolicy.GoodsMask));
                    if (purchasePolicy.SpendingPermille is { } spendingPermille) inputs.Add(new SetPublicSpendingCommand(c, c, spendingPermille));
                }
            }
            if (options.Shock && tick - 1 == options.ShockYear * Year)
            {
                for (int c = 1; c <= countries; c++)
                {
                    inputs.Add(new SetTaxRateCommand(c, c, Simulation.MaxTaxBasisPoints));
                    inputs.Add(new SetPublicSpendingCommand(c, c, 0));
                }
            }
            if (options.Shock && tick - 1 == (options.ShockYear + options.ShockYears) * Year)
            {
                for (int c = 1; c <= countries; c++)
                {
                    inputs.Add(new SetTaxRateCommand(c, c, sim.Ruleset.Rules.InitialTaxBasisPoints));
                    inputs.Add(new SetPublicSpendingCommand(c, c, sim.Ruleset.Rules.InitialSpendingPermille));
                }
            }
            sim.RunTick(inputs);

            bool isLate = tick > lateStart;
            EconomyDiagnostics diag = sim.Diagnostics;
            if (isLate)
            {
                lateDays++;
                for (int i = 0; i < diag.Cohorts.Length; i++)
                {
                    CohortFlowDiagnostic f = diag.Cohorts[i];
                    cohortIncome[i] += (f.Wages + f.Dividends + f.PublicSpending - f.TaxPaid).Milli;
                    divByRecipient[1 + KindOf(start, f.CohortId)] += f.Dividends.Milli;
                    wageByKind[KindOf(start, f.CohortId)] += f.Wages.Milli;
                    taxTotal += f.TaxPaid.Milli;
                    spendTotal += f.PublicSpending.Milli;
                    capInjTotal += f.CapitalInjected.Milli;
                    purchaseHouseholds += f.Purchases.Milli;
                }
                foreach (TreasuryFlowDiagnostic t in diag.Treasuries)
                {
                    divByRecipient[0] += t.Dividends.Milli;
                    capInjTotal += t.CapitalInjected.Milli;
                    treasuryInjected += t.CapitalInjected.Milli;
                }
            }

            if (tick % Month != 0) continue;
            EconomySnapshot snap = sim.Economy;
            EconomyAudit audit = sim.Audit;
            violations += audit.Violations.Length;
            if (audit.Minted != minted0) mintDrift = true;
            long population = snap.Population;
            minPopRatio = Math.Min(minPopRatio, (double)population / startPopulation);
            Money treasury = SumTreasury(sim);
            minTreasury = Math.Min(minTreasury, treasury.Milli);

            Acc acc = isLate ? late : early;
            acc.Samples++;
            long workforce = 0, employed = 0;
            double needsWeighted = 0;
            Money households = Money.Zero;
            foreach (CohortSnapshot c in snap.Cohorts)
            {
                workforce += c.Population * rules.Labour.WorkforcePermille / 1000;
                employed += c.Employed;
                needsWeighted += (double)c.NeedSatisfactionPermille * c.Population;
                households += c.Cash;
            }
            Money companyCash = Money.Zero;
            long jobCap = 0, target = 0, companyEmployed = 0;
            foreach (CompanySnapshot c in snap.Companies)
            {
                companyCash += c.Cash;
                jobCap += c.Jobs;
                target += c.TargetJobs;
                companyEmployed += c.Employed;
            }
            double total = households.Milli + companyCash.Milli + treasury.Milli;
            acc.Employment += (double)employed / workforce;
            acc.Needs += needsWeighted / population / 1000.0;
            acc.HouseholdShare += households.Milli / total;
            acc.CompanyShare += companyCash.Milli / total;
            acc.TreasuryShare += treasury.Milli / total;
            acc.JobCapOverWorkforce += (double)jobCap / workforce;
            acc.TargetOverWorkforce += (double)target / workforce;
            acc.TreasuryPerCapita += treasury.Milli / 1000.0 / population;

            EconomyFlowSnapshot flows = sim.EconomyFlows;
            double activeLabour = 0, producedUnits = 0, capacityUnits = 0;
            foreach (RecipeDefinition recipe in rules.Recipes) activeLabour += flows.Produced[recipe.OutputGood - 1].Milli / 1000.0 * (recipe.LabourPerBatch.Milli / (double)recipe.OutputAmount.Milli);
            for (int g = 1; g <= goodCount; g++)
            {
                bool processed = rules.Recipes.Any(rc => rc.OutputGood == g);
                producedUnits += flows.Produced[g - 1].Milli / 1000.0;
                if (!processed) activeLabour += flows.Produced[g - 1].Milli / 1000.0;
            }
            foreach (CompanySnapshot c in snap.Companies) capacityUnits += c.Capacity.Milli / 1000.0;
            acc.ActiveShare += activeLabour / workforce;
            acc.IdleShare += Math.Max(0, employed - activeLabour) / workforce;
            acc.Utilization += capacityUnits <= 0 ? 0 : producedUnits / capacityUnits;
            double govSpend = 0, govOrdered = 0, govFunded = 0, govBought = 0;
            foreach (CountryFlowSnapshot cf in flows.Countries) govSpend += cf.GovernmentPurchases.Milli / 1000.0;
            foreach (MarketSnapshot market in snap.Markets)
            {
                foreach (MarketGoodSnapshot g in market.Goods)
                {
                    double price = g.Price.Milli / 1000.0;
                    govOrdered += g.GovOrdered.Milli / 1000.0 * price;
                    govFunded += g.GovFunded.Milli / 1000.0 * price;
                    govBought += g.GovBought.Milli / 1000.0 * price;
                }
            }
            acc.GovSpend += govSpend;
            acc.GovOrdered += govOrdered;
            acc.GovFunded += govFunded;
            acc.GovBought += govBought;

            long prefilled = 0, inputOk = 0, cashOk = 0;
            int starved = 0, cashBound = 0, processors = 0, companiesCount = 0, zeroTarget = 0;
            var hireByCompany = new Dictionary<int, HiringDiagnostic>();
            foreach (HiringDiagnostic h in diag.Hiring) hireByCompany[h.CompanyId] = h;
            var perCountryStage = new double[countries + 1, 5];
            foreach (CompanySnapshot c in snap.Companies)
            {
                HiringDiagnostic h = hireByCompany[c.Id];
                int t = h.NextTarget;
                int byInputs = h.InputLimit >= 0 ? Math.Min(t, h.InputLimit) : t;
                int byCash = Math.Min(byInputs, h.Affordable);
                prefilled += c.Jobs;
                inputOk += byInputs;
                cashOk += byCash;
                companiesCount++;
                if (t == 0) zeroTarget++;
                if (c.RecipeId != 0)
                {
                    processors++;
                    if (h.InputLimit < t) starved++;
                }
                if (byCash < byInputs) cashBound++;
                perCountryStage[c.CountryId, 0] += c.Jobs;
                perCountryStage[c.CountryId, 1] += t;
                perCountryStage[c.CountryId, 2] += byInputs;
                perCountryStage[c.CountryId, 3] += byCash;
                perCountryStage[c.CountryId, 4] += c.Employed;
                GoodAcc ga = goodAcc[c.CountryId, c.OutputGood];
                if (isLate)
                {
                    ga.Jobs += c.Jobs;
                    ga.Target += c.TargetJobs;
                    ga.Employed += c.Employed;
                    ga.Companies++;
                    if (c.RecipeId != 0 && h.InputLimit < t) ga.Starved++;
                    if (byCash < byInputs) ga.CashBound++;
                }
            }
            acc.NextTargetOverWorkforce += (double)Sum(perCountryStage, 1) / workforce;
            acc.InputOkOverWorkforce += (double)inputOk / workforce;
            acc.CashOkOverWorkforce += (double)cashOk / workforce;
            acc.StarvedShare += processors == 0 ? 0 : (double)starved / processors;
            acc.CashBoundShare += (double)cashBound / companiesCount;
            acc.ZeroTargetShare += (double)zeroTarget / companiesCount;

            int cells = 0, floorCells = 0, ceilCells = 0, rawFloor = 0, rawCells = 0, procFloor = 0, procCells = 0;
            double floorGlut = 0; int floorGlutN = 0;
            foreach (MarketSnapshot market in snap.Markets)
            {
                foreach (MarketGoodSnapshot g in market.Goods)
                {
                    Money basePrice = rules.Goods[g.GoodId - 1].BasePrice;
                    bool isRaw = sim.World().Goods[g.GoodId - 1].IsRaw;
                    bool atFloor = g.Price <= basePrice.MulRatio(rules.PriceFloorPermille, 1000);
                    bool atCeiling = g.Price >= basePrice.MulRatio(rules.PriceCeilingPermille, 1000);
                    cells++;
                    if (atFloor) floorCells++;
                    if (atCeiling) ceilCells++;
                    if (isRaw) { rawCells++; if (atFloor) rawFloor++; } else { procCells++; if (atFloor) procFloor++; }
                    if (atFloor && g.Demand.Milli > 0) { floorGlut += (double)g.Supply.Milli / g.Demand.Milli; floorGlutN++; }
                    if (isLate)
                    {
                        GoodAcc ga = goodAcc[market.CountryId, g.GoodId];
                        ga.PriceRatio += (double)g.Price.Milli / basePrice.Milli;
                        ga.Supply += g.Supply.Milli / 1000.0;
                        ga.Demand += g.Demand.Milli / 1000.0;
                        ga.Volume += g.Volume.Milli / 1000.0;
                        ga.FloorSamples += atFloor ? 1 : 0;
                        ga.CeilSamples += atCeiling ? 1 : 0;
                        ga.Samples++;
                    }
                }
            }
            acc.FloorShare += (double)floorCells / cells;
            acc.CeilShare += (double)ceilCells / cells;
            acc.RawFloorShare += (double)rawFloor / rawCells;
            acc.ProcFloorShare += (double)procFloor / procCells;
            acc.FloorGlut += floorGlutN == 0 ? 0 : floorGlut / floorGlutN;

            if (isLate)
            {
                var kindPop = new double[kinds];
                double basketWeighted = 0;
                foreach (CohortSnapshot c in snap.Cohorts)
                {
                    cohortPop[c.Id - 1] += c.Population;
                    kindPopDays[c.KindIndex] += c.Population;
                    MarketSnapshot m = snap.Markets[c.CountryId - 1];
                    double basket = 0;
                    foreach (int need in rules.CohortKinds[c.KindIndex].NeedGoods) basket += m.Goods[need - 1].Price.Milli / 1000.0 * rules.ConsumptionPerPerson.Milli / 1000.0;
                    basketWeighted += basket * c.Population;
                    kindPop[c.KindIndex] += c.Population;
                }
                acc.BasketPerCapita += basketWeighted / population;
                double labourNeed = 0;
                foreach (CohortSnapshot c in snap.Cohorts)
                {
                    double perUnit = 0;
                    foreach (int need in rules.CohortKinds[c.KindIndex].NeedGoods) perUnit += ChainLabour(rules, need);
                    labourNeed += c.Population * rules.ConsumptionPerPerson.Milli / 1000.0 * perUnit;
                }
                acc.StructuralLabour += labourNeed / workforce;
                for (int c = 1; c <= countries; c++)
                {
                    CountryAcc ca = countryAcc[c];
                    ca.Samples++;
                    long pop = 0, wf = 0, emp = 0;
                    double needs = 0;
                    foreach (CohortSnapshot co in snap.Cohorts)
                    {
                        if (co.CountryId != c) continue;
                        pop += co.Population;
                        wf += co.Population * rules.Labour.WorkforcePermille / 1000;
                        emp += co.Employed;
                        needs += (double)co.NeedSatisfactionPermille * co.Population;
                    }
                    ca.Employment += wf == 0 ? 0 : (double)emp / wf;
                    ca.Needs += pop == 0 ? 0 : needs / pop / 1000.0;
                    ca.Population += pop;
                    for (int s = 0; s < 5; s++) ca.Stage[s] += wf == 0 ? 0 : perCountryStage[c, s] / wf;
                }
            }
        }

        EconomySnapshot end = sim.Economy;
        var result = new SeedResult();
        Row r = result.Summary;
        r.Add("seed", seed);
        r.Add("pop_start", startPopulation);
        r.Add("pop_end", end.Population);
        r.Add("pop_ratio_end", (double)end.Population / startPopulation);
        r.Add("pop_ratio_min", minPopRatio);
        r.Add("pop_bound_ok", end.Population >= startPopulation * 3 / 10 && end.Population <= startPopulation * 5 ? 1 : 0);
        r.Add("employment_y1_10", early.Mean(early.Employment));
        r.Add("employment_y11_20", late.Mean(late.Employment));
        r.Add("consumed_units_per_person_per_need_good_day", rules.ConsumptionPerPerson.Milli / 1000.0 * late.Mean(late.Needs));
        r.Add("active_work_y11_20", late.Mean(late.ActiveShare));
        r.Add("idle_employment_y11_20", late.Mean(late.IdleShare));
        r.Add("capacity_utilization_y11_20", late.Mean(late.Utilization));
        r.Add("gov_spend_per_day", late.Mean(late.GovSpend));
        r.Add("gov_ordered_value_per_day", late.Mean(late.GovOrdered));
        r.Add("gov_funded_value_per_day", late.Mean(late.GovFunded));
        r.Add("gov_bought_value_per_day", late.Mean(late.GovBought));
        r.Add("gov_unfilled_share", late.GovOrdered <= 0 ? 0 : 1 - late.GovBought / late.GovOrdered);
        r.Add("needs_y1_10", early.Mean(early.Needs));
        r.Add("needs_y11_20", late.Mean(late.Needs));
        r.Add("price_floor_share", late.Mean(late.FloorShare));
        r.Add("price_ceiling_share", late.Mean(late.CeilShare));
        r.Add("raw_floor_share", late.Mean(late.RawFloorShare));
        r.Add("processed_floor_share", late.Mean(late.ProcFloorShare));
        r.Add("floor_good_supply_over_demand", late.Mean(late.FloorGlut));
        Money endTreasury = SumTreasury(sim);
        r.Add("treasury_start", startTreasury.Milli / 1000.0);
        r.Add("treasury_end", endTreasury.Milli / 1000.0);
        r.Add("treasury_min", minTreasury / 1000.0);
        r.Add("treasury_per_capita_late", late.Mean(late.TreasuryPerCapita));
        r.Add("money_total_end", sim.Audit.TotalMoney.Milli / 1000.0);
        r.Add("money_share_households", late.Mean(late.HouseholdShare));
        r.Add("money_share_companies", late.Mean(late.CompanyShare));
        r.Add("money_share_treasury", late.Mean(late.TreasuryShare));
        double divSum = divByRecipient.Sum();
        r.Add("dividend_per_day_total", divSum / lateDays / 1000.0);
        r.Add("dividend_share_treasury", divSum <= 0 ? 0 : divByRecipient[0] / divSum);
        for (int k = 0; k < kinds; k++) r.Add("dividend_share_" + rules.CohortKinds[k].Key.Replace("cohort.", ""), divSum <= 0 ? 0 : divByRecipient[1 + k] / divSum);
        double wageSum = wageByKind.Sum();
        r.Add("wages_per_day_total", wageSum / lateDays / 1000.0);
        r.Add("tax_per_day_total", taxTotal / lateDays / 1000.0);
        r.Add("public_spending_per_day_total", spendTotal / lateDays / 1000.0);
        r.Add("capital_injection_per_day", capInjTotal / lateDays / 1000.0);
        r.Add("capital_injection_from_treasury_share", capInjTotal <= 0 ? 0 : treasuryInjected / capInjTotal);
        r.Add("household_purchases_per_day", purchaseHouseholds / lateDays / 1000.0);
        var perCapitaIncome = new List<double>();
        for (int i = 0; i < cohortIncome.Length; i++)
        {
            double avgPop = cohortPop[i] / late.Samples;
            double perCapita = avgPop <= 0 ? 0 : cohortIncome[i] / lateDays / avgPop / 1000.0;
            perCapitaIncome.Add(perCapita);
            kindIncome[KindOf(start, i + 1)] += cohortIncome[i];
        }
        r.Add("income_gini_cohorts", Stats.Gini(perCapitaIncome));
        for (int k = 0; k < kinds; k++) r.Add("income_per_capita_day_" + rules.CohortKinds[k].Key.Replace("cohort.", ""), kindIncome[k] / lateDays / (kindPopDays[k] / late.Samples) / 1000.0);
        double meanIncome = kindIncome.Sum() / lateDays / (kindPopDays.Sum() / late.Samples) / 1000.0;
        r.Add("income_per_capita_day", meanIncome);
        r.Add("basket_cost_per_capita_day", late.Mean(late.BasketPerCapita));
        r.Add("income_over_basket", meanIncome / late.Mean(late.BasketPerCapita));
        var cashPerCapita = end.Cohorts.Select(c => c.Population == 0 ? 0 : c.Cash.Milli / 1000.0 / c.Population).ToList();
        r.Add("cash_gini_cohorts_end", Stats.Gini(cashPerCapita));
        r.Add("structural_labour_demand_full_needs_over_workforce", late.Mean(late.StructuralLabour));
        r.Add("jobs_capacity_over_workforce", late.Mean(late.JobCapOverWorkforce));
        r.Add("target_jobs_over_workforce", late.Mean(late.TargetOverWorkforce));
        r.Add("next_target_over_workforce", late.Mean(late.NextTargetOverWorkforce));
        r.Add("input_limited_jobs_over_workforce", late.Mean(late.InputOkOverWorkforce));
        r.Add("cash_limited_jobs_over_workforce", late.Mean(late.CashOkOverWorkforce));
        r.Add("processors_input_starved_share", late.Mean(late.StarvedShare));
        r.Add("companies_cash_bound_share", late.Mean(late.CashBoundShare));
        r.Add("companies_zero_target_share", late.Mean(late.ZeroTargetShare));
        int collapsed = 0, dead = 0;
        double worstCountry = 1;
        for (int c = 1; c <= countries; c++)
        {
            double ratio = (double)end.Cohorts.Where(x => x.CountryId == c).Sum(x => x.Population) / start.Cohorts.Where(x => x.CountryId == c).Sum(x => x.Population);
            worstCountry = Math.Min(worstCountry, ratio);
            if (ratio < 0.5) collapsed++;
            if (ratio < 0.1) dead++;
        }
        r.Add("countries_collapsed_below_50pct", collapsed);
        r.Add("countries_dead_below_10pct", dead);
        r.Add("worst_country_pop_ratio_end", worstCountry);
        r.Add("ledger_violations", violations);
        r.Add("mint_drift", mintDrift ? 1 : 0);

        for (int g = 1; g <= goodCount; g++)
        {
            double wfTotal = 0;
            foreach (CohortSnapshot c in end.Cohorts) wfTotal += c.Population * rules.Labour.WorkforcePermille / 1000.0;
            var row = new Row();
            row.Add("seed", seed);
            row.Add("good", g);
            double price = 0, supply = 0, demand = 0, volume = 0, floor = 0, ceil = 0, samples = 0, jobs = 0, tgt = 0, emp = 0, comp = 0, starved = 0, cashBound = 0;
            for (int c = 1; c <= countries; c++)
            {
                GoodAcc ga = goodAcc[c, g];
                price += ga.PriceRatio; supply += ga.Supply; demand += ga.Demand; volume += ga.Volume; floor += ga.FloorSamples; ceil += ga.CeilSamples; samples += ga.Samples;
                jobs += ga.Jobs; tgt += ga.Target; emp += ga.Employed; comp += ga.Companies; starved += ga.Starved; cashBound += ga.CashBound;
            }
            double s = Math.Max(1, late.Samples);
            row.Add("price_over_base", price / Math.Max(1, samples));
            row.Add("floor_share", floor / Math.Max(1, samples));
            row.Add("ceiling_share", ceil / Math.Max(1, samples));
            row.Add("supply_per_cell", supply / Math.Max(1, samples));
            row.Add("demand_per_cell", demand / Math.Max(1, samples));
            row.Add("volume_per_cell", volume / Math.Max(1, samples));
            row.Add("jobs_capacity_over_workforce", jobs / s / wfTotal);
            row.Add("target_jobs_over_workforce", tgt / s / wfTotal);
            row.Add("employed_over_workforce", emp / s / wfTotal);
            row.Add("starved_firm_samples_share", comp == 0 ? 0 : starved / comp);
            row.Add("cash_bound_firm_samples_share", comp == 0 ? 0 : cashBound / comp);
            result.Goods.Add(row);
        }

        for (int c = 1; c <= countries; c++)
        {
            CountryAcc ca = countryAcc[c];
            var row = new Row();
            row.Add("seed", seed);
            row.Add("country", c);
            int missing = 0;
            for (int g = 1; g <= goodCount; g++)
            {
                if (sim.World().Goods[g - 1].IsRaw && !rawPresent[c, g]) missing++;
            }
            long popStart = start.Cohorts.Where(x => x.CountryId == c).Sum(x => x.Population);
            long popEnd = end.Cohorts.Where(x => x.CountryId == c).Sum(x => x.Population);
            double n = Math.Max(1, ca.Samples);
            row.Add("raw_goods_missing", missing);
            row.Add("pop_ratio_end", (double)popEnd / popStart);
            row.Add("employment_y11_20", ca.Employment / n);
            row.Add("collapsed", (double)popEnd / popStart < 0.5 ? 1 : 0);
            row.Add("needs_y11_20", ca.Needs / n);
            row.Add("jobs_capacity_over_workforce", ca.Stage[0] / n);
            row.Add("next_target_over_workforce", ca.Stage[1] / n);
            row.Add("input_limited_over_workforce", ca.Stage[2] / n);
            row.Add("cash_limited_over_workforce", ca.Stage[3] / n);
            row.Add("employed_over_workforce", ca.Stage[4] / n);
            row.Add("treasury_end", sim.Countries()[c - 1].Treasury.Milli / 1000.0);
            result.Countries.Add(row);
        }
        return result;
    }

    /// <summary>Worker-days needed to make one unit of a good, including all inputs down to deposits (extractors: one worker-day per unit).</summary>
    internal static double ChainLabour(EconomicRules rules, int good)
    {
        foreach (RecipeDefinition recipe in rules.Recipes)
        {
            if (recipe.OutputGood != good) continue;
            double perBatch = recipe.LabourPerBatch.Milli / 1000.0;
            foreach (RecipeInput input in recipe.Inputs) perBatch += input.Amount.Milli / 1000.0 * ChainLabour(rules, input.GoodId);
            return perBatch / (recipe.OutputAmount.Milli / 1000.0);
        }
        return 1;
    }

    private static double Sum(double[,] a, int column)
    {
        double s = 0;
        for (int i = 0; i < a.GetLength(0); i++) s += a[i, column];
        return s;
    }

    private static int KindOf(EconomySnapshot start, int cohortId) => start.Cohorts[cohortId - 1].KindIndex;

    private static int KindOf(EconomySnapshot start, CohortSnapshot cohort) => start.Cohorts[cohort.Id - 1].KindIndex;

    private static Money SumTreasury(Simulation sim)
    {
        Money total = Money.Zero;
        foreach (CountryInfo c in sim.Countries()) total += c.Treasury;
        return total;
    }

    private sealed class Acc
    {
        internal int Samples;
        internal double Employment, Needs, HouseholdShare, CompanyShare, TreasuryShare, JobCapOverWorkforce, TargetOverWorkforce, TreasuryPerCapita;
        internal double NextTargetOverWorkforce, InputOkOverWorkforce, CashOkOverWorkforce, StarvedShare, CashBoundShare, ZeroTargetShare;
        internal double ActiveShare, IdleShare, Utilization, GovSpend, GovOrdered, GovFunded, GovBought;
        internal double StructuralLabour, FloorShare, CeilShare, RawFloorShare, ProcFloorShare, FloorGlut, BasketPerCapita;

        internal double Mean(double total) => Samples == 0 ? 0 : total / Samples;
    }

    private sealed class GoodAcc
    {
        internal double PriceRatio, Supply, Demand, Volume, FloorSamples, CeilSamples, Samples, Jobs, Target, Employed, Companies, Starved, CashBound;
    }

    private sealed class CountryAcc
    {
        internal int Samples;
        internal double Employment, Needs, Population;
        internal double[] Stage = new double[5];
    }
}
