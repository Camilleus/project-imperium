using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Imperium.Experiments;

internal static class Program
{
    private const string Usage = """
        Imperium.Experiments - deterministic economy experiment harness.

        dotnet run --project tools/Imperium.Experiments -c Release -- [options]
          --variants a,b+c,d@shock   variant list; '+' composes ruleset changes, '@shock' adds the year-5 tax/spending shock (default: baseline)
          --seeds N                  seeds 1..N (default 30)
          --first-seed S             first seed (default 1)
          --years Y                  simulated years (default 20)
          --countries C              countries per world (default 4)
          --out DIR                  output directory (default experiment-output)
          --probe SEED COUNTRY d1,d2  print companies/markets of one country on given days (uses the first --variants entry; put --variants first)
          --firm-audit               per-firm-kind and macro audit table of the first --variants entry (TEON-0158)
          --list                     print the variant catalogue
        Output per variant: <name>.seeds.csv, <name>.goods.csv, <name>.countries.csv, <name>.summary.csv, and a console summary of distributions.
        """;

    private static int Main(string[] args)
    {
        string variants = "baseline";
        int seeds = 30, years = 20, countries = 4;
        ulong firstSeed = 1;
        string outDir = "experiment-output";
        string audit = "";
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--variants": variants = args[++i]; break;
                case "--seeds": seeds = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--first-seed": firstSeed = ulong.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--years": years = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--countries": countries = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--out": outDir = args[++i]; break;
                case "--probe":
                    Probe.Run(ulong.Parse(args[++i], CultureInfo.InvariantCulture), variants, int.Parse(args[++i], CultureInfo.InvariantCulture), args[++i].Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray());
                    return 0;
                case "--firm-audit": audit = "firm"; break;
                case "--capacity-audit": audit = "capacity"; break;
                case "--guarantee-audit": audit = "guarantee"; break;
                case "--list": Console.WriteLine(string.Join(Environment.NewLine, Variants.Catalogue)); return 0;
                default: Console.WriteLine(Usage); return args[i] is "-h" or "--help" ? 0 : 2;
            }
        }
        if (audit == "firm") { FirmAudit.Run(seeds, firstSeed, years, countries, variants, outDir); return 0; }
        if (audit == "guarantee") { GuaranteeAudit.Run(seeds, firstSeed, countries, outDir); return 0; }
        if (audit == "capacity") { CapacityAudit.Run(seeds, firstSeed, countries, variants, outDir); return 0; }
        Directory.CreateDirectory(outDir);
        foreach (string name in variants.Split(',', StringSplitOptions.RemoveEmptyEntries)) RunVariant(name, seeds, firstSeed, years, countries, outDir);
        return 0;
    }

    private static void RunVariant(string fullName, int seeds, ulong firstSeed, int years, int countries, string outDir)
    {
        bool shock = fullName.EndsWith("@shock", StringComparison.Ordinal);
        string name = shock ? fullName[..^"@shock".Length] : fullName;
        var options = new RunOptions(fullName, years, countries, shock, 5, 2);
        var results = new SeedResult[seeds];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, seeds, i => results[i] = Runner.Run(firstSeed + (ulong)i, options, rules => Variants.ApplyAll(rules, name)));
        string file = fullName.Replace('@', '_').Replace('+', '_');
        WriteRows(Path.Combine(outDir, file + ".seeds.csv"), results.Select(r => r.Summary));
        WriteRows(Path.Combine(outDir, file + ".goods.csv"), results.SelectMany(r => r.Goods));
        WriteRows(Path.Combine(outDir, file + ".countries.csv"), results.SelectMany(r => r.Countries));

        Row first = results[0].Summary;
        var summary = new StringBuilder("metric,min,p10,median,p90,max,mean\n");
        Console.WriteLine($"## {fullName}  ({seeds} seeds x {years} years, {watch.Elapsed.TotalSeconds:F1}s)");
        Console.WriteLine("| metric | min | p10 | median | p90 | max | mean |");
        Console.WriteLine("|---|---|---|---|---|---|---|");
        for (int m = 1; m < first.Names.Count; m++)
        {
            double[] d = Stats.Distribution(results.Select(r => r.Summary.Values[m]));
            string line = string.Join(",", d.Select(Fmt));
            summary.Append(first.Names[m]).Append(',').Append(line).Append('\n');
            Console.WriteLine($"| {first.Names[m]} | {string.Join(" | ", d.Select(Fmt))} |");
        }
        File.WriteAllText(Path.Combine(outDir, file + ".summary.csv"), summary.ToString());
        Console.WriteLine();
    }

    private static string Fmt(double v) => Math.Abs(v) >= 1000 ? v.ToString("F0", CultureInfo.InvariantCulture) : v.ToString("0.####", CultureInfo.InvariantCulture);

    private static void WriteRows(string path, IEnumerable<Row> rows)
    {
        var sb = new StringBuilder();
        bool header = true;
        foreach (Row row in rows)
        {
            if (header) { sb.Append(string.Join(",", row.Names)).Append('\n'); header = false; }
            sb.Append(string.Join(",", row.Values.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture)))).Append('\n');
        }
        File.WriteAllText(path, sb.ToString());
    }
}
