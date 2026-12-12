using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Imperium.Sim;
using Imperium.Sim.World;
using Xunit;

namespace Imperium.Sim.Tests;

public class WorldGenerationTests
{
    public static TheoryData<ulong, int> SeedsAndCountries()
    {
        var data = new TheoryData<ulong, int>();
        foreach (int countries in new[] { 1, 2, 3, 4, 5, 7, 24 })
        {
            for (ulong seed = 0; seed < 60; seed++) data.Add(seed, countries);
        }
        return data;
    }

    private static string Dump(WorldInfo world)
    {
        var text = new StringBuilder();
        CultureInfo c = CultureInfo.InvariantCulture;
        text.Append(world.Map.Width.ToString(c)).Append('x').Append(world.Map.Height.ToString(c)).Append(':').AppendJoin(',', world.Map.CellProvince).Append('\n');
        foreach (ProvinceInfo p in world.Provinces)
        {
            text.Append($"P{p.Id} {p.Name} o{p.Owner} {p.Terrain} c{p.Coastal} r{p.HasRiver} @{p.CenterX},{p.CenterY} n{p.CellCount} pop{p.Population} nb[{string.Join(',', p.Neighbours)}] s[{string.Join(',', p.Settlements)}] d[{string.Join(',', p.Deposits.Select(d => d.GoodId + "x" + d.Richness))}]\n");
        }
        foreach (SettlementInfo s in world.Settlements) text.Append($"S{s.Id} {s.Name} p{s.Province} {s.Kind} {s.Population} @{s.X},{s.Y}\n");
        return text.ToString();
    }

    [Fact]
    public void DemoWorld_HasTheM1Shape()
    {
        WorldInfo world = WorldGenerator.Generate(42, 4);
        Assert.Equal(24, world.Provinces.Length);
        Assert.Equal(14, world.Settlements.Length);
        Assert.Equal(12, world.Goods.Length);
        Assert.Equal(6, world.Goods.Count(g => g.IsRaw));
        Assert.Equal(48 * 32, world.Map.CellProvince.Length);
        for (int country = 1; country <= 4; country++) Assert.Equal(6, world.Provinces.Count(p => p.Owner == country));
    }

    [Theory]
    [MemberData(nameof(SeedsAndCountries))]
    public void GeneratedWorld_SatisfiesAllInvariants(ulong seed, int countries)
    {
        WorldInfo world = WorldGenerator.Generate(seed, countries);
        Assert.Empty(WorldValidator.Validate(world, countries));
    }

    [Fact]
    public void Sweep_ThousandSeeds_AllProduceValidWorlds()
    {
        for (ulong seed = 0; seed < 1000; seed++)
        {
            ImmutableArray<string> errors = WorldValidator.Validate(WorldGenerator.Generate(seed * 7919 + 13, 4), 4);
            Assert.True(errors.IsEmpty, $"seed {seed * 7919 + 13}: {string.Join("; ", errors)}");
        }
    }

    [Fact]
    public void SameSeedAndConfiguration_ProduceIdenticalWorlds()
    {
        for (ulong seed = 0; seed < 25; seed++) Assert.Equal(Dump(WorldGenerator.Generate(seed, 4)), Dump(WorldGenerator.Generate(seed, 4)));
    }

    [Fact]
    public void DifferentSeeds_ProduceDifferentWorlds()
    {
        string[] dumps = Enumerable.Range(0, 50).Select(seed => Dump(WorldGenerator.Generate((ulong)seed, 4))).ToArray();
        Assert.Equal(dumps.Length, dumps.Distinct().Count());
    }

    [Fact]
    public void CountryCount_ChangesOwnershipButNotGeography()
    {
        WorldInfo four = WorldGenerator.Generate(7, 4);
        WorldInfo three = WorldGenerator.Generate(7, 3);
        Assert.Equal(four.Map.CellProvince.ToArray(), three.Map.CellProvince.ToArray());
        Assert.NotEqual(four.Provinces.Select(p => p.Owner), three.Provinces.Select(p => p.Owner));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(-1)]
    public void Generate_RejectsUnsupportedCountryCounts(int countries)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldGenerator.Generate(1, countries));
    }

    [Fact]
    public void Ids_AreUniqueAndSequential()
    {
        WorldInfo world = WorldGenerator.Generate(11, 4);
        Assert.Equal(Enumerable.Range(1, 24), world.Provinces.Select(p => p.Id));
        Assert.Equal(Enumerable.Range(1, 14), world.Settlements.Select(s => s.Id));
        Assert.Equal(Enumerable.Range(1, 12), world.Goods.Select(g => g.Id));
        Assert.Equal(world.Provinces.Length, world.Provinces.Select(p => p.Name).Distinct().Count());
        Assert.Equal(world.Settlements.Length + world.Provinces.Length, world.Provinces.Select(p => p.Name).Concat(world.Settlements.Select(s => s.Name)).Distinct().Count());
    }

    [Fact]
    public void Settlements_AreSpreadOverCountriesWithOneCityEach()
    {
        for (ulong seed = 0; seed < 50; seed++)
        {
            WorldInfo world = WorldGenerator.Generate(seed, 4);
            for (int country = 1; country <= 4; country++)
            {
                SettlementInfo[] own = world.Settlements.Where(s => world.Provinces[s.Province - 1].Owner == country).ToArray();
                Assert.InRange(own.Length, 3, 4);
                Assert.Equal(1, own.Count(s => s.Kind == "city"));
            }
            Assert.All(world.Settlements, s => Assert.Contains(s.Kind, new[] { "city", "town", "village" }));
        }
    }

    [Fact]
    public void Resources_CoverEveryRawGoodAndFeedEveryCountry()
    {
        for (ulong seed = 0; seed < 100; seed++)
        {
            WorldInfo world = WorldGenerator.Generate(seed, 4);
            int[] present = world.Provinces.SelectMany(p => p.Deposits).Select(d => d.GoodId).Distinct().OrderBy(g => g).ToArray();
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, present);
            for (int country = 1; country <= 4; country++)
            {
                Assert.Contains(world.Provinces.Where(p => p.Owner == country).SelectMany(p => p.Deposits), d => d.GoodId is Goods.Grain or Goods.Fish);
            }
        }
    }

    [Fact]
    public void Geography_HasCoastsRiversAndMoreThanOneTerrain()
    {
        WorldInfo world = WorldGenerator.Generate(42, 4);
        Assert.Contains(world.Provinces, p => p.Coastal);
        Assert.Contains(world.Provinces, p => !p.Coastal);
        Assert.Contains(world.Provinces, p => p.HasRiver);
        Assert.True(world.Provinces.Select(p => p.Terrain).Distinct().Count() >= 3);
    }

    private static WorldInfo Valid() => WorldGenerator.Generate(42, 4);

    private static void AssertViolation(WorldInfo world, string fragment) =>
        Assert.Contains(WorldValidator.Validate(world, 4), e => e.Contains(fragment, StringComparison.Ordinal));

    private static WorldInfo WithProvince(WorldInfo w, int id, Func<ProvinceInfo, ProvinceInfo> change) =>
        w with { Provinces = w.Provinces.Select(p => p.Id == id ? change(p) : p).ToImmutableArray() };

    [Fact]
    public void Validator_AcceptsAValidWorld() => Assert.Empty(WorldValidator.Validate(Valid(), 4));

    [Fact]
    public void Validator_RejectsSelfAdjacency() =>
        AssertViolation(WithProvince(Valid(), 1, p => p with { Neighbours = p.Neighbours.Insert(0, 1).Sort() }), "adjacent to itself");

    [Fact]
    public void Validator_RejectsAsymmetricAdjacency()
    {
        WorldInfo w = Valid();
        int neighbour = w.Provinces[0].Neighbours[0];
        AssertViolation(WithProvince(w, neighbour, p => p with { Neighbours = p.Neighbours.Remove(1) }), "not symmetric");
    }

    [Fact]
    public void Validator_RejectsDanglingNeighbour() =>
        AssertViolation(WithProvince(Valid(), 1, p => p with { Neighbours = p.Neighbours.Add(99) }), "does not exist");

    [Fact]
    public void Validator_RejectsUnknownOwner() =>
        AssertViolation(WithProvince(Valid(), 3, p => p with { Owner = 9 }), "is not a country");

    [Fact]
    public void Validator_RejectsCountryWithoutProvinces()
    {
        WorldInfo w = Valid();
        w = w with { Provinces = w.Provinces.Select(p => p.Owner == 4 ? p with { Owner = 1 } : p).ToImmutableArray() };
        AssertViolation(w, "owns no province");
    }

    [Fact]
    public void Validator_RejectsNonContiguousCountry()
    {
        WorldInfo w = Valid();
        ProvinceInfo far = w.Provinces.First(p => p.Owner == 4);
        AssertViolation(WithProvince(w, far.Id, p => p with { Owner = 1 }), "not contiguous");
    }

    [Fact]
    public void Validator_RejectsInvalidDeposits()
    {
        AssertViolation(WithProvince(Valid(), 1, p => p with { Deposits = ImmutableArray.Create(new DepositInfo(7, 1)) }), "invalid good");
        AssertViolation(WithProvince(Valid(), 1, p => p with { Deposits = ImmutableArray.Create(new DepositInfo(1, 1), new DepositInfo(1, 2)) }), "duplicate deposit");
        AssertViolation(WithProvince(Valid(), 1, p => p with { Deposits = ImmutableArray.Create(new DepositInfo(1, 9)) }), "richness");
    }

    [Fact]
    public void Validator_RejectsSettlementProblems()
    {
        WorldInfo w = Valid();
        SettlementInfo first = w.Settlements[0];
        SettlementInfo second = w.Settlements[1];
        AssertViolation(w with { Settlements = w.Settlements.SetItem(1, second with { Province = first.Province }) }, "already has a settlement");
        AssertViolation(w with { Settlements = w.Settlements.SetItem(0, first with { Province = 99 }) }, "does not exist");
        AssertViolation(w with { Settlements = w.Settlements.SetItem(0, first with { Population = 0 }) }, "population");
        AssertViolation(w with { Settlements = w.Settlements.SetItem(0, first with { X = 0, Y = 0 }) }, "outside its province");
    }

    [Fact]
    public void Validator_RejectsMapProblems()
    {
        WorldInfo w = Valid();
        AssertViolation(w with { Map = w.Map with { CellProvince = w.Map.CellProvince.SetItem(0, 99) } }, "unknown province");
        AssertViolation(w with { Map = w.Map with { CellProvince = w.Map.CellProvince.RemoveAt(0) } }, "does not match dimensions");
        int cell = w.Map.CellProvince.Select((p, i) => (p, i)).First(x => x.p == 5).i;
        int stranger = w.Map.CellProvince[0] == 5 ? 6 : w.Map.CellProvince[0];
        AssertViolation(w with { Map = w.Map with { CellProvince = w.Map.CellProvince.SetItem(cell, stranger) } }, "cell count");
    }

    [Fact]
    public void Simulation_ExposesTheGeneratedWorldAndHashesIt()
    {
        var parameters = new WorldParams(42, 4, ImmutableArray.Create(1));
        Simulation sim = Simulation.Create(parameters);
        Assert.Equal(Dump(WorldGenerator.Generate(42, 4)), Dump(sim.World()));
        Assert.Equal(Simulation.Create(parameters).StateHash(), sim.StateHash());

        Simulation other = Simulation.Create(new WorldParams(43, 4, ImmutableArray.Create(1)));
        Assert.NotEqual(other.StateHash(), sim.StateHash());
    }

    [Fact]
    public void RunningTicks_DoesNotChangeTheWorld()
    {
        Simulation sim = Simulation.Create(new WorldParams(42, 4, ImmutableArray.Create(1)));
        string before = Dump(sim.World());
        for (int i = 0; i < 400; i++) sim.RunTick(Array.Empty<SimCommand>());
        Assert.Equal(before, Dump(sim.World()));
    }
}
