using System.Globalization;
using System.IO;
using System.Text;
using Imperium.Core.Hashing;

namespace Imperium.DeterminismProbe;

public sealed record ProbeResult(ulong Seed, ulong[] TickHashes, ulong FinalHash, ScenarioStats Stats, string? InvariantViolation);

public static class ProbeRunner
{
    public const int FormatVersion = 1;

    public static ProbeResult Run(ulong seed, int ticks)
    {
        var scenario = new Scenario(seed);
        var hashes = new ulong[ticks];
        var chain = new StateHasher();
        string? violation = scenario.CheckInvariants();
        for (int t = 0; t < ticks && violation is null; t++)
        {
            scenario.Step(t);
            hashes[t] = scenario.Hash(t);
            chain.Add(hashes[t]);
            violation = scenario.CheckInvariants();
            if (violation is not null) violation = $"tick {t}: {violation}";
        }
        return new ProbeResult(seed, hashes, chain.Value, scenario.Stats, violation);
    }

    public static void Write(TextWriter writer, ProbeResult result)
    {
        var inv = CultureInfo.InvariantCulture;
        writer.Write(string.Create(inv, $"seed={result.Seed} ticks={result.TickHashes.Length}\n"));
        for (int t = 0; t < result.TickHashes.Length; t++)
        {
            writer.Write(string.Create(inv, $"seed={result.Seed} tick={t} hash={result.TickHashes[t]:x16}\n"));
        }
        ScenarioStats s = result.Stats;
        var sb = new StringBuilder();
        sb.Append(inv, $"seed={result.Seed} final={result.FinalHash:x16}\n");
        sb.Append(inv, $"seed={result.Seed} stats settlements={s.Settlements} merchants={s.Merchants} population={s.Population} money={s.TotalMoney} ");
        sb.Append(inv, $"famines={s.Famines} revolts={s.Revolts} foundings={s.Foundings} abandonments={s.Abandonments} trades={s.Trades} chronicle={s.ChronicleEntries}\n");
        sb.Append(inv, $"seed={result.Seed} invariants={(result.InvariantViolation ?? "ok")}\n");
        writer.Write(sb.ToString());
    }
}
