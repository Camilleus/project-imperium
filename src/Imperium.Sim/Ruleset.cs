using System;
using System.Collections.Immutable;
using Imperium.Core.Hashing;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Sim;

/// <summary>Numeric rules that change gameplay. Anything here is part of the world's identity.</summary>
public sealed record RuleParameters(int MaxTaxBasisPoints, int InitialTaxBasisPoints, int InitialSpendingPermille = 1000)
{
    /// <summary>Raw goods every country must have a deposit of. A scenario with trade or substitution may name fewer; the generator and validator both enforce this list.</summary>
    public ImmutableArray<int> GuaranteedDeposits { get; init; } = WorldGenerator.DefaultGuaranteedDeposits;
}

/// <summary>
/// The rules a world runs under. Contains simulation-affecting data only; colours, textures and display text belong to presentation
/// and must never be added here.
/// </summary>
public sealed record Ruleset(string Key, int Version, string WorldKey, string ScenarioKey, RuleParameters Rules, EconomicRules? Economy = null)
{
    public static Ruleset HistoricalM1 { get; } = new("historical.mvp", 1, "historical", "m1-default", new RuleParameters(Simulation.MaxTaxBasisPoints, 1000), HistoricalRuleset.Economy);

    internal void Validate()
    {
        if (string.IsNullOrEmpty(Key) || string.IsNullOrEmpty(WorldKey) || string.IsNullOrEmpty(ScenarioKey)) throw new ArgumentException("Ruleset keys must be set");
        if (Version < 1) throw new ArgumentException("Ruleset version must be positive");
        if (Rules.MaxTaxBasisPoints is < 0 or > 10_000) throw new ArgumentException("MaxTaxBasisPoints must be 0..10000");
        if (Rules.GuaranteedDeposits.IsDefault) throw new ArgumentException("GuaranteedDeposits must be initialized");
        foreach (int good in Rules.GuaranteedDeposits)
        {
            if (good < 1 || good > Goods.All.Length || !Goods.All[good - 1].IsRaw) throw new ArgumentException("GuaranteedDeposits must name raw goods");
        }
        if (Rules.InitialSpendingPermille is < 0 or > 1000) throw new ArgumentException("InitialSpendingPermille must be 0..1000");
        if (Rules.InitialTaxBasisPoints < 0 || Rules.InitialTaxBasisPoints > Rules.MaxTaxBasisPoints) throw new ArgumentException("InitialTaxBasisPoints must be within 0..MaxTaxBasisPoints");
    }
}

/// <summary>Identity of the content a state was produced under. <see cref="ManifestHash"/> covers keys, ruleset version, rule parameters and the goods table.</summary>
public readonly record struct WorldIdentity(string WorldKey, string ScenarioKey, string RulesetKey, int RulesetVersion, ulong ManifestHash);

public static class ContentManifest
{
    /// <summary>Hashes everything that changes simulation behaviour. Good display names are excluded on purpose.</summary>
    public static ulong Hash(Ruleset ruleset, WorldInfo world)
    {
        ArgumentNullException.ThrowIfNull(ruleset);
        ArgumentNullException.ThrowIfNull(world);
        var hasher = new StateHasher();
        AddText(ref hasher, ruleset.Key);
        hasher.Add(ruleset.Version);
        AddText(ref hasher, ruleset.WorldKey);
        AddText(ref hasher, ruleset.ScenarioKey);
        hasher.Add(ruleset.Rules.MaxTaxBasisPoints);
        hasher.Add(ruleset.Rules.InitialTaxBasisPoints);
        hasher.Add(ruleset.Rules.InitialSpendingPermille);
        hasher.Add(ruleset.Rules.GuaranteedDeposits.Length);
        foreach (int good in ruleset.Rules.GuaranteedDeposits) hasher.Add(good);
        (ruleset.Economy ?? HistoricalRuleset.Economy).AddTo(ref hasher);
        hasher.Add(world.Goods.Length);
        foreach (GoodInfo good in world.Goods)
        {
            hasher.Add(good.Id);
            AddText(ref hasher, good.Key);
            hasher.Add(good.IsRaw ? 1 : 0);
        }
        return hasher.Value;
    }

    internal static void AddText(ref StateHasher hasher, string text)
    {
        hasher.Add(text.Length);
        foreach (char c in text) hasher.Add((int)c);
    }
}
