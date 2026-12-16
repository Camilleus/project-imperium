using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.IO;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Headless;

/// <summary>
/// <c>run --seed N --ticks N [--countries N] [--set-tax tick:country:basisPoints]... [--set-spending tick:country:permille]... [--handover tick:country:controller]...</c>
/// Creates a world, submits scripted commands as controller 1 at the given ticks, hands countries over through host system commands, advances, and prints a deterministic report.
/// </summary>
public static class HeadlessRunner
{
    private sealed record ScriptedTax(long Tick, int Country, int BasisPoints);

    private sealed record ScriptedSpending(long Tick, int Country, int Permille);

    private sealed record ScriptedHandover(long Tick, int Country, int Controller);

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || args[0] != "run")
        {
            error.WriteLine("usage: run --seed N --ticks N [--countries N] [--set-tax tick:country:basisPoints]... [--set-spending tick:country:permille]... [--handover tick:country:controller]...");
            return 2;
        }

        ulong seed = 42;
        long ticks = 360;
        int countries = 4;
        var script = new List<ScriptedTax>();
        var spendingScript = new List<ScriptedSpending>();
        var handovers = new List<ScriptedHandover>();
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
                    case "--set-spending":
                        string[] sp = value.Split(':');
                        if (sp.Length != 3) throw new FormatException("--set-spending expects tick:country:permille");
                        spendingScript.Add(new ScriptedSpending(long.Parse(sp[0], CultureInfo.InvariantCulture), int.Parse(sp[1], CultureInfo.InvariantCulture), int.Parse(sp[2], CultureInfo.InvariantCulture)));
                        break;
                    case "--handover":
                        string[] h = value.Split(':');
                        if (h.Length != 3) throw new FormatException("--handover expects tick:country:controller");
                        handovers.Add(new ScriptedHandover(long.Parse(h[0], CultureInfo.InvariantCulture), int.Parse(h[1], CultureInfo.InvariantCulture), int.Parse(h[2], CultureInfo.InvariantCulture)));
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

        var player = new ControllerId(1);
        var host = new SimHost(new NewWorldOptions(seed, countries, ImmutableArray.Create(player)));
        output.WriteLine($"world seed={seed} countries={countries} hash={host.Server.World.StateHash:x16}");

        script.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        handovers.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        spendingScript.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        int nextSpending = 0;
        int next = 0;
        int nextHandover = 0;
        while (host.Tick < ticks)
        {
            while (nextHandover < handovers.Count && handovers[nextHandover].Tick <= host.Tick)
            {
                ScriptedHandover step = handovers[nextHandover++];
                var country = new CountryId(step.Country);
                foreach (GrantView grant in host.Server.Grants)
                {
                    if (grant.Country == country) host.SubmitSystem(new RevokeControl(grant.Controller, country));
                }
                long request = host.SubmitSystem(new GrantControl(new ControllerId(step.Controller), country, Permission.Sovereign));
                output.WriteLine($"tick={host.Tick} submit request={request} handover country={step.Country} controller={step.Controller}");
            }
            while (next < script.Count && script[next].Tick <= host.Tick)
            {
                ScriptedTax step = script[next++];
                long request = host.Submit(new SetTaxRate(player, new CountryId(step.Country), step.BasisPoints));
                output.WriteLine($"tick={host.Tick} submit request={request} set-tax country={step.Country} bp={step.BasisPoints}");
            }
            while (nextSpending < spendingScript.Count && spendingScript[nextSpending].Tick <= host.Tick)
            {
                ScriptedSpending step = spendingScript[nextSpending++];
                long request = host.Submit(new SetPublicSpending(player, new CountryId(step.Country), step.Permille));
                output.WriteLine($"tick={host.Tick} submit request={request} set-spending country={step.Country} permille={step.Permille}");
            }
            host.Advance(1);
            foreach (CommandResult result in host.DrainResults())
            {
                output.WriteLine($"tick={result.Tick} result request={result.RequestId} {(result.Accepted ? "accepted" : "rejected:" + result.Reason)}");
            }
        }

        WorldSnapshot snapshot = host.Server.World;
        output.WriteLine($"date={snapshot.Year}-{snapshot.Month:D2}-{snapshot.Day:D2} tick={snapshot.Tick}");
        output.WriteLine($"provinces={snapshot.Provinces.Length} settlements={snapshot.Settlements.Length} goods={snapshot.Goods.Length} cells={snapshot.Map.Width}x{snapshot.Map.Height}");
        foreach (CountryView country in snapshot.Countries)
        {
            string controller = country.Control switch { ControlRelation.Human => "human", ControlRelation.Ai => "ai", _ => "none" };
            output.WriteLine($"country {country.Id.Value} {country.Name} controller={controller} tax_bp={country.TaxBasisPoints} treasury_milli={country.TreasuryMilli}");
        }
        if (snapshot.Economy is { } economy)
        {
            foreach (CountryEconomyView view in economy.Countries)
            {
                output.WriteLine($"economy {view.Country.Value} pop={view.Population} workforce={view.Workforce} employed={view.Employed} satisfaction_permille={view.NeedSatisfactionPermille} household_milli={view.HouseholdCashMilli} company_milli={view.CompanyCashMilli} treasury_milli={view.TreasuryMilli}");
                output.WriteLine($"prices {view.Country.Value} " + string.Join(" ", view.Goods.Select(g => $"{g.Good.Value}={g.PriceMilli}")));
            }
        }
        output.WriteLine($"hash={snapshot.StateHash:x16}");
        return 0;
    }
}
