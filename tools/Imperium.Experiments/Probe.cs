using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Imperium.Sim;
using Imperium.Sim.Economy;

namespace Imperium.Experiments;

/// <summary>Prints one country's companies and markets on selected days of a single run, for manual inspection.</summary>
internal static class Probe
{
    internal static void Run(ulong seed, string variant, int country, int[] days)
    {
        ImmutableArray<int> players = Enumerable.Range(1, 4).ToImmutableArray();
        Simulation sim = Simulation.Create(new WorldParams(seed, 4, players, Ruleset.HistoricalM1 with { Economy = Variants.ApplyAll(HistoricalRuleset.Economy, variant), Rules = Variants.ApplyPolicy(Ruleset.HistoricalM1.Rules, variant) }));
        foreach (int day in days.OrderBy(d => d))
        {
            while (sim.Tick < day) sim.RunTick(Array.Empty<SimInput>());
            EconomySnapshot s = sim.Economy;
            EconomyDiagnostics d = sim.Diagnostics;
            Console.WriteLine($"--- day {day} country {country}");
            Console.WriteLine("id recipe good jobs target employed cash stock sold nextTarget inputLimit affordable");
            foreach (CompanySnapshot c in s.Companies.Where(c => c.CountryId == country))
            {
                HiringDiagnostic h = d.Hiring.First(x => x.CompanyId == c.Id);
                Console.WriteLine(string.Join(" ", new object[] { c.Id, c.RecipeId, c.OutputGood, c.Jobs, c.TargetJobs, c.Employed, F(c.Cash.Milli), F(c.Stock.Milli), F(c.Sold.Milli), h.NextTarget, h.InputLimit, h.Affordable }));
            }
            Console.WriteLine("good price supply demand volume");
            foreach (MarketGoodSnapshot g in s.Markets[country - 1].Goods) Console.WriteLine($"{g.GoodId} {F(g.Price.Milli)} {F(g.Supply.Milli)} {F(g.Demand.Milli)} {F(g.Volume.Milli)}");
            Console.WriteLine("cohort kind pop employed cash needs");
            foreach (CohortSnapshot c in s.Cohorts.Where(c => c.CountryId == country)) Console.WriteLine($"{c.Id} {c.KindIndex} {c.Population} {c.Employed} {F(c.Cash.Milli)} {c.NeedSatisfactionPermille}");
        }
    }

    private static string F(long milli) => (milli / 1000.0).ToString("0.##", CultureInfo.InvariantCulture);
}
