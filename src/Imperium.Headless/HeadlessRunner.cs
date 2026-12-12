using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Headless;

/// <summary>
/// <c>run --seed N --ticks N [--countries N] [--set-tax tick:country:basisPoints]...</c>
/// Creates a world, submits scripted commands as player 1 at the given ticks, advances, and prints a deterministic report.
/// </summary>
public static class HeadlessRunner
{
    private sealed record ScriptedTax(long Tick, int Country, int BasisPoints);

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || args[0] != "run")
        {
            error.WriteLine("usage: run --seed N --ticks N [--countries N] [--set-tax tick:country:basisPoints]...");
            return 2;
        }

        ulong seed = 42;
        long ticks = 360;
        int countries = 4;
        var script = new List<ScriptedTax>();
        try
        {
            for (int i = 1; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length) throw new FormatException($"missing value for {args[i]}");
                string value = args[i + 1];
                switch (args[i])
                {
                    case "--seed": seed = ulong.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--ticks": ticks = long.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--countries": countries = int.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--set-tax":
                        string[] parts = value.Split(':');
                        if (parts.Length != 3) throw new FormatException("--set-tax expects tick:country:basisPoints");
                        script.Add(new ScriptedTax(long.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture)));
                        break;
                    default: throw new FormatException($"unknown option {args[i]}");
                }
            }
            if (ticks < 0 || countries < 1) throw new FormatException("ticks must be >= 0 and countries >= 1");
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            error.WriteLine(e.Message);
            return 2;
        }

        var player = new PlayerId(1);
        var host = new SimHost(new NewWorldOptions(seed, countries, ImmutableArray.Create(player)));
        output.WriteLine($"world seed={seed} countries={countries} hash={host.Snapshot.StateHash:x16}");

        script.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        int next = 0;
        while (host.Tick < ticks)
        {
            while (next < script.Count && script[next].Tick <= host.Tick)
            {
                ScriptedTax step = script[next++];
                long request = host.Submit(new SetTaxRate(player, new CountryId(step.Country), step.BasisPoints));
                output.WriteLine($"tick={host.Tick} submit request={request} set-tax country={step.Country} bp={step.BasisPoints}");
            }
            host.Advance(1);
            foreach (CommandResult result in host.DrainResults())
            {
                output.WriteLine($"tick={result.Tick} result request={result.RequestId} {(result.Accepted ? "accepted" : "rejected:" + result.Reason)}");
            }
        }

        WorldSnapshot snapshot = host.Snapshot;
        output.WriteLine($"date={snapshot.Year}-{snapshot.Month:D2}-{snapshot.Day:D2} tick={snapshot.Tick}");
        output.WriteLine($"provinces={snapshot.Provinces.Length} settlements={snapshot.Settlements.Length} goods={snapshot.Goods.Length} cells={snapshot.Map.Width}x{snapshot.Map.Height}");
        foreach (CountryView country in snapshot.Countries)
        {
            string controller = country.Controller is { } p ? "player" + p.Value.ToString(CultureInfo.InvariantCulture) : "ai";
            output.WriteLine($"country {country.Id.Value} {country.Name} controller={controller} tax_bp={country.TaxBasisPoints} treasury_milli={country.TreasuryMilli}");
        }
        output.WriteLine($"hash={snapshot.StateHash:x16}");
        return 0;
    }
}
