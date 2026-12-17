using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Imperium.Api;
using Imperium.Host.AI;

namespace Imperium.Host;

/// <summary>Raised when a save cannot be loaded. The message names the reason: unreadable, wrong format version, other content, or corrupted state.</summary>
public sealed class SaveException : Exception
{
    public SaveException(string message) : base(message)
    {
    }
}

/// <summary>
/// Versioned text save of a game: how the world was created, every applied command with its tick, the commands still queued, and the state hash.
/// Loading re-creates the world and replays the command log through the normal validated path, then refuses the save unless the state hash matches.
/// No AI or other decision code runs during a load; only recorded commands are applied.
/// </summary>
public static class SaveGame
{
    /// <summary>Written version. Version 2 (no <c>ai</c> line) is still read: see <see cref="Load"/>.</summary>
    public const int FormatVersion = 3;
    private const int OldestReadable = 2;
    private const string Magic = "IMPERIUM-SAVE";
    private const long MaxTick = 360L * 200;

    public static string Save(SimHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host.Tick > MaxTick) throw new SaveException("The game is older than 200 years; this build cannot load a save of that age, so it will not write one.");
        WorldSnapshot world = host.Server.World;
        var sb = new StringBuilder();
        sb.Append(Magic).Append(' ').Append(FormatVersion.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("world ").Append(world.Identity.WorldKey).Append(' ').Append(world.Identity.ScenarioKey).Append(' ').Append(world.Identity.RulesetKey).Append(' ')
            .Append(world.Identity.RulesetVersion.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(world.Identity.ManifestHash.ToString("x16", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("seed ").Append(host.Options.Seed.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("countries ").Append(host.Options.CountryCount.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("players ").Append(host.Options.Spectator ? "spectator" : host.Options.Players.IsDefaultOrEmpty ? "-" : string.Join(",", host.Options.Players.Select(p => p.Value.ToString(CultureInfo.InvariantCulture)))).Append('\n');
        sb.Append("tick ").Append(host.Tick.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("hash ").Append(world.StateHash.ToString("x16", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("ai ").Append(host.AiConfiguration.Serialize()).Append('\n');
        var commandText = new StringBuilder();
        foreach (LoggedCommand entry in host.CommandLog.Concat(host.PendingCommands)) commandText.Append(Line(entry)).Append('\n');
        sb.Append(commandText);
        sb.Append("end ").Append(Checksum(commandText.ToString()).ToString("x16", CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }

    public static SimHost Load(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 8 || !lines[0].StartsWith(Magic + " ", StringComparison.Ordinal)) throw new SaveException("This is not an Imperium save file.");
        if (!int.TryParse(lines[0][(Magic.Length + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version < OldestReadable || version > FormatVersion)
            throw new SaveException($"Unsupported save format version '{lines[0][(Magic.Length + 1)..]}'; this build reads versions {OldestReadable} to {FormatVersion}.");
        int first = version >= 3 ? 8 : 7;
        if (lines.Length < first + 1) throw new SaveException("The save is truncated.");
        if (!lines[^1].StartsWith("end ", StringComparison.Ordinal)) throw new SaveException("The save is truncated.");

        try
        {
            string[] world = Fields(lines[1], "world", 5);
            ulong seed = ulong.Parse(Fields(lines[2], "seed", 1)[0], NumberStyles.None, CultureInfo.InvariantCulture);
            int countries = int.Parse(Fields(lines[3], "countries", 1)[0], NumberStyles.None, CultureInfo.InvariantCulture);
            string playerText = Fields(lines[4], "players", 1)[0];
            bool spectator = playerText == "spectator";
            ImmutableArray<ControllerId> players = playerText is "-" or "spectator"
                ? ImmutableArray<ControllerId>.Empty
                : playerText.Split(',').Select(p => new ControllerId(int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture))).ToImmutableArray();
            long tick = long.Parse(Fields(lines[5], "tick", 1)[0], NumberStyles.None, CultureInfo.InvariantCulture);
            ulong hash = ulong.Parse(Fields(lines[6], "hash", 1)[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (tick > MaxTick) throw new SaveException("The save claims an implausible game age.");
            var recorded = new StringBuilder();
            for (int i = first; i < lines.Length - 1; i++) recorded.Append(lines[i]).Append('\n');
            if (Checksum(recorded.ToString()) != ulong.Parse(Fields(lines[^1], "end", 1)[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                throw new SaveException("The save is corrupted: the command list does not match its checksum.");

            AIConfiguration configuration;
            if (version >= 3)
            {
                if (!lines[7].StartsWith("ai ", StringComparison.Ordinal)) throw new SaveException("The save has no AI configuration line.");
                try
                {
                    configuration = AIConfiguration.Parse(lines[7][3..]);
                }
                catch (AIConfigurationException e)
                {
                    throw new SaveException("The save cannot be loaded: " + e.Message);
                }
            }
            else configuration = spectator ? AIConfiguration.AdaptiveTax() : AIConfiguration.Off;

            var host = new SimHost(new NewWorldOptions(seed, countries, players, world[2]) { Spectator = spectator });
            WorldIdentityView identity = host.Server.World.Identity;
            if (identity.WorldKey != world[0] || identity.ScenarioKey != world[1] || identity.RulesetKey != world[2]
                || identity.RulesetVersion != int.Parse(world[3], NumberStyles.None, CultureInfo.InvariantCulture)
                || identity.ManifestHash != ulong.Parse(world[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                throw new SaveException("The save was made with different game content (world, ruleset or rule values) and cannot be loaded by this build.");

            for (int i = first; i < lines.Length - 1; i++)
            {
                LoggedCommand entry = ParseCommand(lines[i]);
                if (entry.Tick < host.Tick || entry.Tick > tick) throw new SaveException("The save lists a command out of order.");
                if (host.Tick < entry.Tick) host.Advance((int)(entry.Tick - host.Tick));
                host.Replay(entry);
            }
            if (host.Tick < tick) host.Advance((int)(tick - host.Tick));
            if (host.Tick != tick || host.Server.World.StateHash != hash)
                throw new SaveException("The save is corrupted or was made by a build with different rules: the replayed state does not match the recorded state.");
            host.DrainResults();
            host.SetAiConfiguration(configuration);
            return host;
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or InvalidOperationException)
        {
            throw new SaveException("The save is unreadable: " + e.Message);
        }
    }

    private static ulong Checksum(string text)
    {
        var hasher = new Imperium.Core.Hashing.StateHasher();
        hasher.Add(text.Length);
        foreach (char c in text) hasher.Add((int)c);
        return hasher.Value;
    }

    private static string[] Fields(string line, string key, int count)
    {
        string[] parts = line.Split(' ');
        if (parts.Length != count + 1 || parts[0] != key) throw new FormatException($"expected '{key}' with {count} value(s)");
        return parts[1..];
    }

    private static string Line(LoggedCommand entry)
    {
        string head = $"command {entry.Tick.ToString(CultureInfo.InvariantCulture)} {entry.RequestId.ToString(CultureInfo.InvariantCulture)} ";
        return head + entry.Command switch
        {
            SetTaxRate c => $"tax {c.Issuer.Value} {c.Country.Value} {c.BasisPoints}",
            SetPublicSpending c => $"spending {c.Issuer.Value} {c.Country.Value} {c.Permille}",
            SetGovernmentPurchases c => $"purchases {c.Issuer.Value} {c.Country.Value} {c.BudgetPermille} {c.GoodsMask}",
            RegisterController c => $"register {c.Controller.Value} {(int)c.Kind}",
            GrantControl c => $"grant {c.Controller.Value} {c.Country.Value} {(int)c.Permissions}",
            RevokeControl c => $"revoke {c.Controller.Value} {c.Country.Value}",
            _ => throw new InvalidOperationException("Command type has no save representation: " + entry.Command.GetType().Name),
        };
    }

    private static LoggedCommand ParseCommand(string line)
    {
        string[] p = line.Split(' ');
        if (p.Length < 5 || p[0] != "command") throw new FormatException("expected a command line");
        long tick = long.Parse(p[1], NumberStyles.None, CultureInfo.InvariantCulture);
        long request = long.Parse(p[2], NumberStyles.None, CultureInfo.InvariantCulture);
        int Int(int index) => int.Parse(p[index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        Command command = p[3] switch
        {
            "tax" when p.Length == 7 => new SetTaxRate(new ControllerId(Int(4)), new CountryId(Int(5)), Int(6)),
            "spending" when p.Length == 7 => new SetPublicSpending(new ControllerId(Int(4)), new CountryId(Int(5)), Int(6)),
            "purchases" when p.Length == 8 => new SetGovernmentPurchases(new ControllerId(Int(4)), new CountryId(Int(5)), Int(6), Int(7)),
            "register" when p.Length == 6 => new RegisterController(new ControllerId(Int(4)), (ControllerKind)Int(5)),
            "grant" when p.Length == 7 => new GrantControl(new ControllerId(Int(4)), new CountryId(Int(5)), (Permission)Int(6)),
            "revoke" when p.Length == 6 => new RevokeControl(new ControllerId(Int(4)), new CountryId(Int(5))),
            _ => throw new FormatException("unknown command '" + p[3] + "'"),
        };
        return new LoggedCommand(tick, request, command);
    }
}
