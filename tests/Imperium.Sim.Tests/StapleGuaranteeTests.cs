using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Sim.Tests;

/// <summary>M1.D: every country is guaranteed the staples it cannot trade for (grain and wood) by the world generator, as a rule of the ruleset.</summary>
public class StapleGuaranteeTests
{
    private static bool Has(WorldInfo world, int country, int good) => world.Provinces.Any(p => p.Owner == country && p.Deposits.Any(d => d.GoodId == good));

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void EveryCountryHasGrainAndWoodAcrossManySeeds(int countries)
    {
        for (ulong seed = 1; seed <= 400; seed++)
        {
            WorldInfo world = WorldGenerator.Generate(seed, countries);
            for (int c = 1; c <= countries; c++)
            {
                Assert.True(Has(world, c, Goods.Grain), $"seed {seed} country {c}: no grain");
                Assert.True(Has(world, c, Goods.Wood), $"seed {seed} country {c}: no wood");
            }
            Assert.DoesNotContain(WorldValidator.Validate(world, countries, WorldGenerator.DefaultGuaranteedDeposits), e => e.Contains("guaranteed", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheGuaranteeOnlyAddsDepositsAndLeavesGeographyAlone()
    {
        for (ulong seed = 1; seed <= 300; seed++)
        {
            WorldInfo raw = WorldGenerator.Generate(seed, 4, ImmutableArray<int>.Empty);
            WorldInfo guaranteed = WorldGenerator.Generate(seed, 4);
            Assert.True(raw.Map.CellProvince.SequenceEqual(guaranteed.Map.CellProvince));
            for (int i = 0; i < raw.Provinces.Length; i++)
            {
                Assert.Equal(raw.Provinces[i].Owner, guaranteed.Provinces[i].Owner);
                Assert.Equal(raw.Provinces[i].Terrain, guaranteed.Provinces[i].Terrain);
                Assert.True(raw.Provinces[i].Neighbours.SequenceEqual(guaranteed.Provinces[i].Neighbours));
                Assert.All(raw.Provinces[i].Deposits, d => Assert.Contains(d, guaranteed.Provinces[i].Deposits));
                Assert.InRange(guaranteed.Provinces[i].Deposits.Length - raw.Provinces[i].Deposits.Length, 0, 2);
            }
            Assert.Equal(raw.Settlements.Select(s => s.Province), guaranteed.Settlements.Select(s => s.Province));
        }
    }

    [Fact]
    public void ACountryThatAlreadyHasTheGoodIsLeftUntouchedSoDiversityRemains()
    {
        int changedCountries = 0;
        int countrySlots = 0;
        for (ulong seed = 1; seed <= 300; seed++)
        {
            WorldInfo raw = WorldGenerator.Generate(seed, 4, ImmutableArray<int>.Empty);
            WorldInfo guaranteed = WorldGenerator.Generate(seed, 4);
            for (int c = 1; c <= 4; c++)
            {
                countrySlots++;
                bool same = raw.Provinces.Where(p => p.Owner == c).Select(p => p.Deposits).SequenceEqual(guaranteed.Provinces.Where(p => p.Owner == c).Select(p => p.Deposits), new DepositsComparer());
                if (!same) changedCountries++;
            }
        }
        Assert.InRange(changedCountries, 1, countrySlots / 5);
    }

    [Fact]
    public void ARulesetMayNameOtherGoodsOrNone()
    {
        WorldInfo none = WorldGenerator.Generate(5, 4, ImmutableArray<int>.Empty);
        WorldInfo stone = WorldGenerator.Generate(5, 4, ImmutableArray.Create(Goods.Stone));
        for (int c = 1; c <= 4; c++) Assert.True(Has(stone, c, Goods.Stone));
        Assert.Empty(WorldValidator.Validate(stone, 4, ImmutableArray.Create(Goods.Stone)));
        Assert.Equal(WorldGenerator.Generate(5, 4, ImmutableArray<int>.Empty).Provinces.Length, none.Provinces.Length);
        Assert.Throws<ArgumentException>(() => WorldGenerator.Generate(5, 4, default));
    }

    [Fact]
    public void TheGuaranteeIsPartOfTheContentIdentityAndTheWorldIsDeterministic()
    {
        var withGuarantee = Ruleset.HistoricalM1;
        var without = Ruleset.HistoricalM1 with { Rules = Ruleset.HistoricalM1.Rules with { GuaranteedDeposits = ImmutableArray<int>.Empty } };
        Simulation a = Simulation.Create(new WorldParams(8, 4, ImmutableArray.Create(1), withGuarantee));
        Simulation b = Simulation.Create(new WorldParams(8, 4, ImmutableArray.Create(1), withGuarantee));
        Simulation c = Simulation.Create(new WorldParams(8, 4, ImmutableArray.Create(1), without));
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.NotEqual(a.Identity.ManifestHash, c.Identity.ManifestHash);
    }

    [Fact]
    public void EveryCountryStartsWithGrainAndWoodProducers()
    {
        for (ulong seed = 1; seed <= 60; seed++)
        {
            Simulation sim = Simulation.Create(new WorldParams(seed, 4, ImmutableArray.Create(1)));
            for (int country = 1; country <= 4; country++)
            {
                Assert.Contains(sim.Economy.Companies, c => c.CountryId == country && c.RecipeId == 0 && c.OutputGood == Goods.Grain);
                Assert.Contains(sim.Economy.Companies, c => c.CountryId == country && c.RecipeId == 0 && c.OutputGood == Goods.Wood);
            }
        }
    }

    [Fact]
    public void InvalidGuaranteeListsAreRejectedByTheRuleset()
    {
        Ruleset bad = Ruleset.HistoricalM1 with { Rules = Ruleset.HistoricalM1.Rules with { GuaranteedDeposits = ImmutableArray.Create(Goods.Bread) } };
        Assert.Throws<ArgumentException>(() => Simulation.Create(new WorldParams(1, 4, ImmutableArray.Create(1), bad)));
    }

    private sealed class DepositsComparer : System.Collections.Generic.IEqualityComparer<ImmutableArray<DepositInfo>>
    {
        public bool Equals(ImmutableArray<DepositInfo> x, ImmutableArray<DepositInfo> y) => x.SequenceEqual(y);

        public int GetHashCode(ImmutableArray<DepositInfo> obj) => obj.Length;
    }
}
