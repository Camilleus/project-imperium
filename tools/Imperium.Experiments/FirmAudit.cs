using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Imperium.Core.Numerics;
using Imperium.Sim;
using Imperium.Sim.Economy;

namespace Imperium.Experiments;

/// <summary>
/// TEON-0158 section 3.2: one row per kind of firm (by output good), averaged per day over the second half of a run and pooled over countries.
/// Wages are recomputed from the ruleset's wage rule at end-of-tick prices (the same formula the tick applies); revenue is units sold times end-of-tick price;
/// input cost is batches times recipe inputs at end-of-tick prices. These are measurement conventions, not ledger entries per firm.
/// </summary>
internal static class FirmAudit
{
    private sealed class Acc
    {
        internal double Firms, Employed, Jobs, Active, CapacityUnits, Produced, Sold, Wages, Revenue, InputCost, Stock, Cash, Samples;
    }

    internal static void Run(int seeds, ulong firstSeed, int years, int countries, string variant, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var perSeed = new Dictionary<int, Acc>[seeds];
        var perSeedMacro = new double[seeds][];
        Parallel.For(0, seeds, i => (perSeed[i], perSeedMacro[i]) = RunSeed(firstSeed + (ulong)i, years, countries, variant));

        EconomicRules rules = Variants.ApplyAll(HistoricalRuleset.Economy, variant);
        var csv = new StringBuilder("good,firms,employed,active,capacity_units,produced,sold,price,wage_rate,wages,revenue,input_cost,profit,stock,cash,out_per_employed,out_per_active,out_per_capacity\n");
        var md = new StringBuilder();
        md.Append("| firm kind (output) | firms | employed | active | capacity | produced/day | sold/day | wages/day | revenue/day | input cost/day | profit/day | stock | produced per employed | per active | utilisation |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (int good in perSeed.SelectMany(d => d.Keys).Distinct().OrderBy(x => x))
        {
            string key = rules.Goods[good - 1].Key.Replace("good.", "", StringComparison.Ordinal);
            double M(Func<Acc, double> f) => Median(perSeed.Where(d => d.ContainsKey(good)).Select(d => f(d[good]) / d[good].Samples));
            double firms = M(a => a.Firms), emp = M(a => a.Employed), act = M(a => a.Active), cap = M(a => a.CapacityUnits), prod = M(a => a.Produced), sold = M(a => a.Sold);
            double wages = M(a => a.Wages), rev = M(a => a.Revenue), inp = M(a => a.InputCost), stock = M(a => a.Stock), cash = M(a => a.Cash);
            double price = rev / Math.Max(sold, 1e-9), rate = wages / Math.Max(emp, 1e-9);
            double profit = rev - wages - inp;
            string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            csv.Append($"{key},{F(firms)},{F(emp)},{F(act)},{F(cap)},{F(prod)},{F(sold)},{F(price)},{F(rate)},{F(wages)},{F(rev)},{F(inp)},{F(profit)},{F(stock)},{F(cash)},{F(prod / Math.Max(emp, 1e-9))},{F(prod / Math.Max(act, 1e-9))},{F(prod / Math.Max(cap, 1e-9))}\n");
            md.Append($"| {key} | {F(firms)} | {F(emp)} | {F(act)} | {F(cap)} | {F(prod)} | {F(sold)} | {F(wages)} | {F(rev)} | {F(inp)} | {F(profit)} | {F(stock)} | {F(prod / Math.Max(emp, 1e-9))} | {F(prod / Math.Max(act, 1e-9))} | {F(prod / Math.Max(cap, 1e-9))} |\n");
        }
        File.WriteAllText(Path.Combine(outDir, "firm-audit.csv"), csv.ToString());
        File.WriteAllText(Path.Combine(outDir, "firm-audit.md"), md.ToString());
        Console.WriteLine(md.ToString());

        string[] names = { "population", "workforce", "employed", "active", "idle_employed", "capacity_units", "produced_units", "wage_income_pc", "dividend_to_treasury_pc", "tax_pc", "public_spending_pc", "household_purchases_pc", "basket_cost_pc", "income_pc", "labour_income_over_value_added" };
        var macro = new StringBuilder("metric,p10,median,p90\n");
        Console.WriteLine("| metric (per day, late half, median [p10-p90] over seeds) | p10 | median | p90 |\n|---|---|---|---|");
        for (int m = 0; m < names.Length; m++)
        {
            double[] v = perSeedMacro.Select(x => x[m]).OrderBy(x => x).ToArray();
            string line = $"{names[m]},{Q(v, 0.1):0.####},{Q(v, 0.5):0.####},{Q(v, 0.9):0.####}";
            macro.Append(line).Append('\n');
            Console.WriteLine($"| {names[m]} | {Q(v, 0.1):0.####} | {Q(v, 0.5):0.####} | {Q(v, 0.9):0.####} |");
        }
        File.WriteAllText(Path.Combine(outDir, "macro-audit.csv"), macro.ToString());
    }

    private static (Dictionary<int, Acc>, double[]) RunSeed(ulong seed, int years, int countries, string variant)
    {
        EconomicRules economy = Variants.ApplyAll(HistoricalRuleset.Economy, variant);
        ImmutableArray<int> players = Enumerable.Range(1, countries).ToImmutableArray();
        Simulation sim = Simulation.Create(new WorldParams(seed, countries, players, Ruleset.HistoricalM1 with { Economy = economy, Rules = Variants.ApplyPolicy(Ruleset.HistoricalM1.Rules, variant) }));
        EconomicRules rules = sim.Ruleset.Economy!;
        int total = years * 360, lateStart = total / 2;
        var byGood = new Dictionary<int, Acc>();
        var macro = new double[15];
        double days = 0;
        for (int tick = 1; tick <= total; tick++)
        {
            sim.RunTick(Array.Empty<SimInput>());
            if (tick <= lateStart) continue;
            days++;
            EconomySnapshot snap = sim.Economy;
            EconomyFlowSnapshot flows = sim.EconomyFlows;
            EconomyDiagnostics diag = sim.Diagnostics;
            var perGoodFirms = new Dictionary<int, Acc>();
            foreach (CompanySnapshot c in snap.Companies)
            {
                if (!byGood.TryGetValue(c.OutputGood, out Acc? acc)) byGood[c.OutputGood] = acc = new Acc();
                MarketSnapshot market = snap.Markets[c.CountryId - 1];
                double price = market.Goods[c.OutputGood - 1].Price.Milli / 1000.0;
                double rate = WageRate(rules, market, c) / 1000.0;
                acc.Firms++;
                acc.Employed += c.Employed;
                acc.Jobs += c.Jobs;
                acc.CapacityUnits += c.Capacity.Milli / 1000.0;
                acc.Sold += c.Sold.Milli / 1000.0;
                acc.Revenue += c.Sold.Milli / 1000.0 * price;
                acc.Wages += rate * c.Employed;
                acc.Stock += c.Stock.Milli / 1000.0;
                acc.Cash += c.Cash.Milli / 1000.0;
            }
            foreach ((int good, Acc acc) in byGood)
            {
                double produced = flows.Produced[good - 1].Milli / 1000.0;
                acc.Produced += produced;
                acc.Active += produced;
            }
            foreach (CompanySnapshot c in snap.Companies)
            {
                if (c.RecipeId == 0) continue;
                RecipeDefinition recipe = rules.Recipes[c.RecipeId - 1];
                MarketSnapshot market = snap.Markets[c.CountryId - 1];
                double batches = c.Sold.Milli / (double)recipe.OutputAmount.Milli;
                foreach (RecipeInput input in recipe.Inputs) byGood[c.OutputGood].InputCost += batches * input.Amount.Milli / 1000.0 * market.Goods[input.GoodId - 1].Price.Milli / 1000.0;
            }
            foreach (Acc a in byGood.Values) a.Samples = days;

            double pop = snap.Population, workforce = 0, employed = 0;
            foreach (CohortSnapshot c in snap.Cohorts) { workforce += c.Population * rules.Labour.WorkforcePermille / 1000.0; employed += c.Employed; }
            double producedUnits = flows.Produced.Sum(q => q.Milli) / 1000.0, capacity = snap.Companies.Sum(c => c.Capacity.Milli) / 1000.0;
            double wages = diag.Cohorts.Sum(f => f.Wages.Milli) / 1000.0, div = diag.Treasuries.Sum(t => t.Dividends.Milli) / 1000.0 + diag.Cohorts.Sum(f => f.Dividends.Milli) / 1000.0;
            double tax = diag.Cohorts.Sum(f => f.TaxPaid.Milli) / 1000.0, spend = diag.Cohorts.Sum(f => f.PublicSpending.Milli) / 1000.0, purch = diag.Cohorts.Sum(f => f.Purchases.Milli) / 1000.0;
            double basket = 0;
            foreach (CohortSnapshot c in snap.Cohorts)
            {
                MarketSnapshot market = snap.Markets[c.CountryId - 1];
                foreach (int g in rules.CohortKinds[c.KindIndex].NeedGoods) basket += rules.ConsumptionPerPerson.Milli / 1000.0 * c.Population * market.Goods[g - 1].Price.Milli / 1000.0;
            }
            double valueAdded = snap.Companies.Sum(c => c.Sold.Milli / 1000.0 * snap.Markets[c.CountryId - 1].Goods[c.OutputGood - 1].Price.Milli / 1000.0) - 0;
            double[] v = { pop, workforce, employed, producedUnits, Math.Max(0, employed - producedUnits), capacity, producedUnits, wages / pop, div / pop, tax / pop, spend / pop, purch / pop, basket / pop, (wages + div + spend - tax) / pop, valueAdded <= 0 ? 0 : wages / valueAdded };
            for (int m = 0; m < macro.Length; m++) macro[m] += v[m];
        }
        for (int m = 0; m < macro.Length; m++) macro[m] /= days;
        return (byGood, macro);
    }

    private static long WageRate(EconomicRules rules, MarketSnapshot market, CompanySnapshot company)
    {
        long output = market.Goods[company.OutputGood - 1].Price.Milli;
        long value;
        if (company.RecipeId == 0) value = output;
        else
        {
            RecipeDefinition recipe = rules.Recipes[company.RecipeId - 1];
            long gross = output * recipe.OutputAmount.Milli / recipe.LabourPerBatch.Milli;
            long inputs = 0;
            foreach (RecipeInput input in recipe.Inputs) inputs += market.Goods[input.GoodId - 1].Price.Milli * input.Amount.Milli / recipe.LabourPerBatch.Milli;
            long added = gross - inputs, floor = gross / 4;
            value = added > floor ? added : floor;
        }
        long wage = value * rules.Labour.WageSharePermille / 1000;
        return Math.Max(wage, rules.WagePerWorker.Milli);
    }

    private static double Median(IEnumerable<double> values) { double[] v = values.OrderBy(x => x).ToArray(); return v.Length == 0 ? 0 : Q(v, 0.5); }
    private static double Q(double[] sorted, double q) => sorted.Length == 0 ? 0 : sorted[(int)Math.Min(sorted.Length - 1, Math.Floor(q * (sorted.Length - 1) + 0.5))];
}

/// <summary>
/// TEON-0158 section 3.1: static structure of each generated country before any tick. For every good, the daily quantity a full need basket requires
/// (direct need plus what recipes consume to make the needed goods), against the capacity the country's deposits and firms provide.
/// </summary>
internal static class CapacityAudit
{
    internal static void Run(int seeds, ulong firstSeed, int countries, string variant, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var csv = new StringBuilder("seed,country,population,good,required_per_day,capacity_per_day,ratio\n");
        var labour = new List<double>();
        var rows = new List<(string Good, double Ratio)>();
        var labourPerCapita = new List<double>();
        for (int i = 0; i < seeds; i++)
        {
            ulong seed = firstSeed + (ulong)i;
            ImmutableArray<int> players = Enumerable.Range(1, countries).ToImmutableArray();
            Simulation sim = Simulation.Create(new WorldParams(seed, countries, players, Ruleset.HistoricalM1 with { Economy = Variants.ApplyAll(HistoricalRuleset.Economy, variant), Rules = Variants.ApplyPolicy(Ruleset.HistoricalM1.Rules, variant) }));
            EconomicRules rules = sim.Ruleset.Economy!;
            EconomySnapshot snap = sim.Economy;
            for (int country = 1; country <= countries; country++)
            {
                double population = snap.Cohorts.Where(c => c.CountryId == country).Sum(c => (double)c.Population);
                int goods = rules.Goods.Length;
                var direct = new double[goods + 1];
                foreach (CohortSnapshot c in snap.Cohorts.Where(c => c.CountryId == country))
                    foreach (int g in rules.CohortKinds[c.KindIndex].NeedGoods) direct[g] += c.Population * rules.ConsumptionPerPerson.Milli / 1000.0;
                var required = (double[])direct.Clone();
                for (int pass = 0; pass < goods; pass++)
                {
                    var next = (double[])direct.Clone();
                    foreach (RecipeDefinition consumer in rules.Recipes)
                        foreach (RecipeInput input in consumer.Inputs)
                            next[input.GoodId] += required[consumer.OutputGood] / (consumer.OutputAmount.Milli / 1000.0) * input.Amount.Milli / 1000.0;
                    required = next;
                }
                double labourDays = 0;
                for (int g = 1; g <= goods; g++)
                {
                    RecipeDefinition? r = rules.Recipes.FirstOrDefault(x => x.OutputGood == g);
                    labourDays += r is null ? required[g] : required[g] / (r.OutputAmount.Milli / 1000.0) * (r.LabourPerBatch.Milli / 1000.0);
                    if (required[g] <= 0) continue;
                    double capacity = snap.Companies.Where(c => c.CountryId == country && c.OutputGood == g && c.RecipeId == 0).Sum(c => c.Capacity.Milli / 1000.0);
                    bool processed = rules.Recipes.Any(x => x.OutputGood == g);
                    if (processed) continue;
                    csv.Append($"{seed},{country},{population},{rules.Goods[g - 1].Key},{required[g]:0.##},{capacity:0.##},{capacity / required[g]:0.####}\n");
                    rows.Add((rules.Goods[g - 1].Key, capacity / required[g]));
                }
                labourPerCapita.Add(labourDays / population);
            }
        }
        File.WriteAllText(Path.Combine(outDir, "capacity-audit.csv"), csv.ToString());
        var md = new StringBuilder("| raw good | countries | p10 capacity/required | median | p90 | share below 1.0 | share below 1.5 |\n|---|---|---|---|---|---|---|\n");
        foreach (var group in rows.GroupBy(r => r.Good).OrderBy(g => g.Key))
        {
            double[] v = group.Select(r => r.Ratio).OrderBy(x => x).ToArray();
            md.Append($"| {group.Key} | {v.Length} | {Stats.Percentile(v, 0.1):0.##} | {Stats.Percentile(v, 0.5):0.##} | {Stats.Percentile(v, 0.9):0.##} | {v.Count(x => x < 1) / (double)v.Length:P0} | {v.Count(x => x < 1.5) / (double)v.Length:P0} |\n");
        }
        double[] lp = labourPerCapita.OrderBy(x => x).ToArray();
        md.Append($"\nLabour-days per person per day needed to produce the full basket: p10 {Stats.Percentile(lp, 0.1):0.###}, median {Stats.Percentile(lp, 0.5):0.###}, p90 {Stats.Percentile(lp, 0.9):0.###} (workforce per person: {HistoricalRuleset.Economy.Labour.WorkforcePermille / 1000.0:0.###}).\n");
        File.WriteAllText(Path.Combine(outDir, "capacity-audit.md"), md.ToString());
        Console.WriteLine(md.ToString());
    }
}

/// <summary>TEON-0158 section 7: what the staple deposit guarantee changes in generated worlds, measured by generating each seed with and without it.</summary>
internal static class GuaranteeAudit
{
    private static readonly Dictionary<int, int[]> FitTerrain = new()
    {
        [Imperium.Sim.World.Goods.Grain] = new[] { 0, 2, 4 },
        [Imperium.Sim.World.Goods.Wood] = new[] { 0, 2 },
    };

    internal static void Run(int seeds, ulong firstSeed, int countries, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var guaranteed = Imperium.Sim.World.WorldGenerator.DefaultGuaranteedDeposits;
        int slots = 0, changedSlots = 0, worldsChanged = 0, nonFitting = 0, added = 0, onlyOtherDepositOfGood = 0;
        var addedByGood = new Dictionary<int, int>();
        var richnessBefore = new List<double>();
        var perCountryAdded = new List<int>();
        for (int i = 0; i < seeds; i++)
        {
            ulong seed = firstSeed + (ulong)i;
            var with = Imperium.Sim.World.WorldGenerator.Generate(seed, countries, guaranteed);
            var without = Imperium.Sim.World.WorldGenerator.Generate(seed, countries, ImmutableArray<int>.Empty);
            bool any = false;
            for (int country = 1; country <= countries; country++)
            {
                slots++;
                bool changed = false;
                int count = 0;
                foreach (var p in with.Provinces.Where(p => p.Owner == country))
                {
                    var before = without.Provinces[p.Id - 1];
                    foreach (var d in p.Deposits)
                    {
                        if (before.Deposits.Any(b => b.GoodId == d.GoodId)) continue;
                        added++;
                        count++;
                        changed = true;
                        addedByGood[d.GoodId] = addedByGood.GetValueOrDefault(d.GoodId) + 1;
                        int terrain = Array.IndexOf(Imperium.Sim.World.WorldGenerator.Terrains.ToArray(), p.Terrain);
                        if (!FitTerrain[d.GoodId].Contains(terrain)) nonFitting++;
                    }
                }
                if (changed) { changedSlots++; any = true; }
                perCountryAdded.Add(count);
            }
            if (any) worldsChanged++;
        }
        _ = richnessBefore;
        _ = onlyOtherDepositOfGood;
        var md = new StringBuilder();
        md.Append($"| measure | value |\n|---|---|\n| worlds | {seeds} |\n| country slots | {slots} |\n| worlds with at least one added deposit | {worldsChanged} ({worldsChanged * 100.0 / seeds:0.#}%) |\n| country slots changed | {changedSlots} ({changedSlots * 100.0 / slots:0.#}%) |\n| deposits added | {added} |\n");
        foreach ((int good, int n) in addedByGood.OrderBy(x => x.Key)) md.Append($"| added: {Imperium.Sim.World.Goods.All[good - 1].Key} | {n} |\n");
        md.Append($"| added on terrain that cannot hold the good by the generator's own terrain table | {nonFitting} ({(added == 0 ? 0 : nonFitting * 100.0 / added):0.#}% of added) |\n| added richness | 3 of max {Imperium.Sim.World.WorldGenerator.MaxRichness} (fixed) |\n");
        File.WriteAllText(Path.Combine(outDir, "guarantee-audit.md"), md.ToString());
        Console.WriteLine(md.ToString());
    }
}
