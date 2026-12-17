using System.Collections.Immutable;
using System.Linq;
using Imperium.Sim;
using Imperium.Sim.World;
using Xunit;

namespace Imperium.Sim.Tests;

/// <summary>TEON-0045-H: the lattice neighbours the allocation relied on are not always map neighbours; the dealing order must follow the real borders.</summary>
public class WorldContiguityTests
{
    [Theory]
    [InlineData(1543UL)]
    [InlineData(1606UL)]
    [InlineData(3269UL)]
    [InlineData(5271UL)]
    public void KnownSeveredLatticeSeeds_ProduceContiguousCountriesAndCreateASimulation(ulong seed)
    {
        foreach (int countries in new[] { 2, 3, 4, 5, 6, 8, 12, 24 })
        {
            WorldInfo world = WorldGenerator.Generate(seed, countries);
            Assert.Empty(WorldValidator.Validate(world, countries));
        }
        Simulation sim = Simulation.Create(new WorldParams(seed, 4, ImmutableArray<int>.Empty));
        Assert.Equal(24, sim.World().Provinces.Length);
    }

    [Fact]
    public void FourCountries_SixThousandSeeds_EveryCountryIsContiguous()
    {
        for (ulong seed = 0; seed < 6000; seed++)
        {
            ImmutableArray<string> errors = WorldValidator.Validate(WorldGenerator.Generate(seed, 4), 4);
            Assert.True(errors.IsEmpty, $"seed {seed}: {string.Join("; ", errors)}");
        }
    }

    [Fact]
    public void EveryCountryCount_ManySeeds_EveryCountryIsContiguousAndNonEmpty()
    {
        for (int countries = 1; countries <= WorldGenerator.MaxCountries; countries++)
        {
            for (ulong seed = 1500; seed < 1700; seed++)
            {
                ImmutableArray<string> errors = WorldValidator.Validate(WorldGenerator.Generate(seed, countries), countries);
                Assert.True(errors.IsEmpty, $"seed {seed}, countries {countries}: {string.Join("; ", errors)}");
            }
        }
    }

    [Fact]
    public void WorldsWhoseMapKeepsEveryLatticeLink_StillGetTheSnakeAllocation()
    {
        for (ulong seed = 0; seed < 1000; seed++)
        {
            WorldInfo world = WorldGenerator.Generate(seed, 4);
            for (int p = 1; p <= 24; p++)
            {
                int row = (p - 1) / WorldGenerator.SiteColumns;
                Assert.True(world.Provinces[p - 1].Owner == row + 1, $"seed {seed} province {p}");
            }
        }
    }

    [Fact]
    public void ResolvedWorld_IsDeterministic()
    {
        foreach (ulong seed in new ulong[] { 1543, 1606, 3269, 5271 })
        {
            WorldInfo a = WorldGenerator.Generate(seed, 4);
            WorldInfo b = WorldGenerator.Generate(seed, 4);
            Assert.Equal(a.Provinces.Select(p => p.Owner), b.Provinces.Select(p => p.Owner));
        }
    }
}
