using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Sim;
using Imperium.Sim.World;

namespace Imperium.Sim.Tests;

public class IdentityTests
{
    private static Simulation Create(Ruleset? ruleset, ulong seed = 42) =>
        Simulation.Create(new WorldParams(seed, 3, ImmutableArray.Create(1), ruleset));

    private static ulong HashAfter(Ruleset? ruleset, ulong seed = 42)
    {
        Simulation sim = Create(ruleset, seed);
        sim.RunTick(Array.Empty<SimInput>());
        return sim.StateHash();
    }

    [Fact]
    public void DefaultRuleset_IsHistoricalM1_AndIdentityIsExposed()
    {
        Simulation sim = Create(null);
        Assert.Equal(new[] { "historical", "m1-default", "historical.mvp", "1" }, new[] { sim.Identity.WorldKey, sim.Identity.ScenarioKey, sim.Identity.RulesetKey, sim.Identity.RulesetVersion.ToString() });
        Assert.NotEqual(0UL, sim.Identity.ManifestHash);
        Assert.Same(Ruleset.HistoricalM1, sim.Ruleset);
    }

    [Fact]
    public void IdenticalConfigurations_ProduceIdenticalIdentityAndHash()
    {
        Assert.Equal(Create(null).Identity, Create(Ruleset.HistoricalM1 with { }).Identity);
        Assert.Equal(HashAfter(null), HashAfter(Ruleset.HistoricalM1 with { }));
    }

    public static TheoryData<string, Ruleset> Variants() => new()
    {
        { "ruleset key", Ruleset.HistoricalM1 with { Key = "historical.alt" } },
        { "ruleset version", Ruleset.HistoricalM1 with { Version = 2 } },
        { "world key", Ruleset.HistoricalM1 with { WorldKey = "beyond-the-walls" } },
        { "scenario key", Ruleset.HistoricalM1 with { ScenarioKey = "other-scenario" } },
        { "max tax", Ruleset.HistoricalM1 with { Rules = Ruleset.HistoricalM1.Rules with { MaxTaxBasisPoints = 3000 } } },
        { "initial tax", Ruleset.HistoricalM1 with { Rules = Ruleset.HistoricalM1.Rules with { InitialTaxBasisPoints = 500 } } },
    };

    [Theory]
    [MemberData(nameof(Variants))]
    public void SimulationAffectingDifference_CannotShareAnIdentityOrAStateHashWithTheSameSeed(string what, Ruleset variant)
    {
        Assert.NotEqual(Create(null).Identity.ManifestHash, Create(variant).Identity.ManifestHash);
        Assert.NotEqual(Create(null).StateHash(), Create(variant).StateHash());
        Assert.NotEqual(HashAfter(null), HashAfter(variant));
        Assert.False(string.IsNullOrEmpty(what));
    }

    [Fact]
    public void Ruleset_ParametersActuallyDriveTheSimulation()
    {
        Ruleset low = Ruleset.HistoricalM1 with { Rules = new RuleParameters(1500, 500) };
        Simulation sim = Create(low);
        Assert.Equal(500, sim.Countries()[0].TaxBasisPoints);
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new SetTaxRateCommand(1, 1, 1501)));
        Assert.Equal(SimReject.None, sim.Validate(new SetTaxRateCommand(1, 1, 1500)));
    }

    [Fact]
    public void GoodsTable_ChangesTheManifest_ButDisplayNamesDoNot()
    {
        WorldInfo world = Create(null).World();
        Ruleset rules = Ruleset.HistoricalM1;
        ulong baseline = ContentManifest.Hash(rules, world);

        GoodInfo first = world.Goods[0];
        WorldInfo renamed = world with { Goods = world.Goods.SetItem(0, first with { Name = "Presentation-only rename" }) };
        Assert.Equal(baseline, ContentManifest.Hash(rules, renamed));

        WorldInfo otherKey = world with { Goods = world.Goods.SetItem(0, first with { Key = first.Key + "_x" }) };
        WorldInfo otherRaw = world with { Goods = world.Goods.SetItem(0, first with { IsRaw = !first.IsRaw }) };
        WorldInfo fewer = world with { Goods = world.Goods.RemoveAt(world.Goods.Length - 1) };
        Assert.NotEqual(baseline, ContentManifest.Hash(rules, otherKey));
        Assert.NotEqual(baseline, ContentManifest.Hash(rules, otherRaw));
        Assert.NotEqual(baseline, ContentManifest.Hash(rules, fewer));
    }

    [Theory]
    [InlineData("", 1, "w", "s", 0, 0)]
    [InlineData("k", 0, "w", "s", 0, 0)]
    [InlineData("k", 1, "", "s", 0, 0)]
    [InlineData("k", 1, "w", "", 0, 0)]
    [InlineData("k", 1, "w", "s", 10_001, 0)]
    [InlineData("k", 1, "w", "s", 100, 101)]
    [InlineData("k", 1, "w", "s", 100, -1)]
    public void InvalidRuleset_IsRejectedAtCreation(string key, int version, string world, string scenario, int max, int initial)
    {
        var ruleset = new Ruleset(key, version, world, scenario, new RuleParameters(max, initial));
        Assert.Throws<ArgumentException>(() => Create(ruleset));
    }
}
