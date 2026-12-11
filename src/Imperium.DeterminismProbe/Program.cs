using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Imperium.DeterminismProbe;

public static class Program
{
    private const int DefaultTicks = 3600;
    private static readonly ulong[] DefaultSeeds = { 1, 2, 3, 42, 20260101 };

    public static int Main(string[] args)
    {
        try
        {
            ulong[] seeds = DefaultSeeds;
            int ticks = DefaultTicks;
            string? outPath = null;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--seeds": seeds = ParseSeeds(Next(args, ref i)); break;
                    case "--ticks": ticks = int.Parse(Next(args, ref i), CultureInfo.InvariantCulture); break;
                    case "--out": outPath = Next(args, ref i); break;
                    default: throw new ArgumentException($"unknown argument '{args[i]}'");
                }
            }
            if (ticks <= 0) throw new ArgumentException("--ticks must be positive");
            if (seeds.Length == 0) throw new ArgumentException("--seeds must not be empty");

            var text = new StringBuilder();
            using var writer = new StringWriter(text) { NewLine = "\n" };
            writer.Write(string.Create(CultureInfo.InvariantCulture, $"# imperium-determinism-probe format={ProbeRunner.FormatVersion} ticks={ticks} seeds={seeds.Length}\n"));
            bool ok = true;
            foreach (ulong seed in seeds)
            {
                ProbeResult first = ProbeRunner.Run(seed, ticks);
                ProbeResult second = ProbeRunner.Run(seed, ticks);
                bool repeatable = first.FinalHash == second.FinalHash && first.TickHashes.AsSpan().SequenceEqual(second.TickHashes);
                ProbeRunner.Write(writer, first);
                writer.Write(string.Create(CultureInfo.InvariantCulture, $"seed={seed} repeatable={(repeatable ? "yes" : "NO")}\n"));
                ok &= first.InvariantViolation is null && repeatable;
            }
            writer.Flush();

            if (outPath is null) Console.Out.Write(text.ToString());
            else File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(false));
            if (!ok) Console.Error.WriteLine("probe failed: invariant violation or non-repeatable run (see output)");
            return ok ? 0 : 2;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string Next(string[] args, ref int i) =>
        ++i < args.Length ? args[i] : throw new ArgumentException($"missing value for '{args[i - 1]}'");

    private static ulong[] ParseSeeds(string csv)
    {
        var list = new List<ulong>();
        foreach (string part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries)) list.Add(ulong.Parse(part, CultureInfo.InvariantCulture));
        return list.ToArray();
    }
}
