using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

namespace Imperium.Host.AI;

/// <summary>Raised when an AI configuration is unknown, unsupported or out of range. The message says which.</summary>
public sealed class AIConfigurationException : Exception
{
    public AIConfigurationException(string message) : base(message)
    {
    }
}

/// <summary>
/// Everything that decides what the AI will do next: which policy, its version, its numeric parameters and how often it is asked. One configuration applies to every
/// AI-governed country. It is part of a save so a loaded game continues with the same decisions; it is never needed to rebuild the past, which is recorded in the command log.
/// </summary>
public sealed record AIConfiguration
{
    public const string AdaptiveTaxId = "adaptive-tax";
    public const int AdaptiveTaxVersion = 1;

    private static readonly string[] AdaptiveKeys = { "min", "max", "step", "cooldown", "low", "high", "reserve" };

    private AIConfiguration(string policyId, int version, ImmutableSortedDictionary<string, int> parameters, int interval)
    {
        PolicyId = policyId;
        PolicyVersion = version;
        Parameters = parameters;
        DecisionIntervalTicks = interval;
    }

    /// <summary>No AI: AI-governed countries keep their policy. A valid, explicit state, not a missing value.</summary>
    public static AIConfiguration Off { get; } = new("off", 0, ImmutableSortedDictionary<string, int>.Empty, 1);

    public string PolicyId { get; }

    public int PolicyVersion { get; }

    public ImmutableSortedDictionary<string, int> Parameters { get; }

    /// <summary>Policies are asked on ticks divisible by this value.</summary>
    public int DecisionIntervalTicks { get; }

    public bool IsOff => PolicyId == "off";

    /// <summary>The M1 AI: the bounded adaptive tax rule with its built-in parameters.</summary>
    public static AIConfiguration AdaptiveTax(int min = 500, int max = 2000, int step = 250, int cooldown = 30, int low = 650, int high = 800, int reserve = 3, int interval = 1) =>
        Create(AdaptiveTaxId, AdaptiveTaxVersion, new Dictionary<string, int> { ["min"] = min, ["max"] = max, ["step"] = step, ["cooldown"] = cooldown, ["low"] = low, ["high"] = high, ["reserve"] = reserve }, interval);

    /// <summary>Validates and builds a configuration; throws <see cref="AIConfigurationException"/> naming the problem.</summary>
    public static AIConfiguration Create(string policyId, int version, IReadOnlyDictionary<string, int> parameters, int interval)
    {
        ArgumentNullException.ThrowIfNull(policyId);
        ArgumentNullException.ThrowIfNull(parameters);
        if (policyId == "off")
        {
            if (version != 0 || parameters.Count != 0) throw new AIConfigurationException("'off' takes no version and no parameters");
            return Off;
        }
        if (policyId != AdaptiveTaxId) throw new AIConfigurationException($"Unknown AI policy '{policyId}'; this build knows '{AdaptiveTaxId}'.");
        if (version != AdaptiveTaxVersion) throw new AIConfigurationException($"Unsupported version {version} of AI policy '{policyId}'; this build supports version {AdaptiveTaxVersion}.");
        if (interval is < 1 or > 360) throw new AIConfigurationException("The decision interval must be 1..360 ticks.");
        string[] keys = parameters.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        if (!keys.SequenceEqual(AdaptiveKeys.OrderBy(k => k, StringComparer.Ordinal))) throw new AIConfigurationException($"Policy '{policyId}' needs exactly the parameters {string.Join(", ", AdaptiveKeys)}.");
        var config = new AIConfiguration(policyId, version, parameters.ToImmutableSortedDictionary(StringComparer.Ordinal), interval);
        try
        {
            config.CreatePolicy();
        }
        catch (ArgumentOutOfRangeException e)
        {
            throw new AIConfigurationException($"Invalid parameters for '{policyId}': {e.ParamName}");
        }
        return config;
    }

    /// <summary>Builds the policy object this configuration names. Pure; holds no state beyond its parameters.</summary>
    public IAIDecisionPolicy CreatePolicy()
    {
        if (IsOff) throw new InvalidOperationException("The 'off' configuration has no policy");
        int P(string key) => Parameters[key];
        return new AdaptiveTaxPolicyAI(P("min"), P("max"), P("step"), P("cooldown"), P("low"), P("high"), P("reserve"));
    }

    /// <summary>One line, no spaces inside a field: <c>off</c> or <c>adaptive-tax 1 interval=1 cooldown=30 ...</c>. Keys are sorted, so equal configurations serialize equally.</summary>
    public string Serialize() => IsOff
        ? "off"
        : string.Join(' ', new[] { PolicyId, PolicyVersion.ToString(CultureInfo.InvariantCulture), "interval=" + DecisionIntervalTicks.ToString(CultureInfo.InvariantCulture) }
            .Concat(Parameters.Select(p => p.Key + "=" + p.Value.ToString(CultureInfo.InvariantCulture))));

    public static AIConfiguration Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) throw new AIConfigurationException("The AI configuration is empty.");
        if (parts[0] == "off") return parts.Length == 1 ? Off : throw new AIConfigurationException("'off' takes no further fields.");
        if (parts.Length < 3 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int version)) throw new AIConfigurationException("Expected: <policy> <version> interval=<n> <parameter>=<n>...");
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string field in parts.Skip(2))
        {
            int eq = field.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0 || !int.TryParse(field[(eq + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)) throw new AIConfigurationException($"Malformed field '{field}'.");
            if (!values.TryAdd(field[..eq], value)) throw new AIConfigurationException($"Duplicate field '{field[..eq]}'.");
        }
        if (!values.Remove("interval", out int interval)) throw new AIConfigurationException("Missing interval.");
        return Create(parts[0], version, values, interval);
    }

    public bool Equals(AIConfiguration? other) => other is not null && Serialize() == other.Serialize();

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Serialize());
}
