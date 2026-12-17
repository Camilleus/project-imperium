using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Numerics;
using Imperium.Sim;

namespace Imperium.Sim.Tests;

public class SimulationTests
{
    private static Simulation Create(ulong seed = 42, int countries = 3, params int[] players) =>
        Simulation.Create(new WorldParams(seed, countries, players.ToImmutableArray()));

    private static SimReject[] Run(Simulation sim, params SimCommand[] commands) => sim.RunTick(commands);

    [Fact]
    public void Create_AssignsStableSequentialIdsAndControllers()
    {
        Simulation sim = Create(1, 3, 7, 9);
        ImmutableArray<CountryInfo> countries = sim.Countries();
        Assert.Equal(new[] { 1, 2, 3 }, countries.Select(c => c.Id));
        Assert.Equal(new[] { 7, 9, 10 }, sim.Grants().Select(g => g.Controller));
        Assert.Equal(new[] { ControllerKind.Human, ControllerKind.Human, ControllerKind.Ai }, sim.Controllers().OrderBy(c => c.Id == 10 ? 99 : c.Id).Select(c => c.Kind));
        Assert.Equal(0, sim.Tick);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    public void Create_RejectsInvalidSizes(int countries, int players)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Simulation.Create(new WorldParams(1, 0, ImmutableArray<int>.Empty)));
        if (countries > 0) Assert.Throws<ArgumentException>(() => Simulation.Create(new WorldParams(1, countries, Enumerable.Range(1, players).ToImmutableArray())));
    }

    [Fact]
    public void Create_RejectsNonPositiveOrDuplicatePlayers()
    {
        Assert.Throws<ArgumentException>(() => Create(1, 3, 0));
        Assert.Throws<ArgumentException>(() => Create(1, 3, -1));
        Assert.Throws<ArgumentException>(() => Create(1, 3, 2, 2));
        Assert.Throws<ArgumentException>(() => Simulation.Create(new WorldParams(1, 3, default)));
    }

    [Fact]
    public void SameSeed_SameHash_DifferentSeed_DifferentHash()
    {
        Assert.Equal(Create(5, 4, 1).StateHash(), Create(5, 4, 1).StateHash());
        Assert.NotEqual(Create(5, 4, 1).StateHash(), Create(6, 4, 1).StateHash());
        Assert.NotEqual(Create(5, 4, 1).StateHash(), Create(5, 4, 2).StateHash());
        Assert.NotEqual(Create(5, 4, 1).StateHash(), Create(5, 5, 1).StateHash());
    }

    [Fact]
    public void RunTick_AdvancesTickAndCalendar()
    {
        Simulation sim = Create();
        for (int i = 0; i < 31; i++) Run(sim);
        Assert.Equal(31, sim.Tick);
        Assert.Equal("1-02-02", sim.Date.ToString());
    }

    [Fact]
    public void RunTick_WithholdsTaxFromWagesWithoutIssuance()
    {
        Simulation untaxed = Create(3, 2, 1);
        Simulation taxed = Create(3, 2, 1);
        Run(untaxed, new SetTaxRateCommand(1, 1, 0));
        Run(taxed, new SetTaxRateCommand(1, 1, 2000));
        Assert.Equal(Money.Zero, untaxed.EconomyFlows.Countries[0].Tax);
        Assert.True(taxed.EconomyFlows.Countries[0].Tax > Money.Zero);
        Assert.Equal(untaxed.Audit.Minted, taxed.Audit.Minted);
        Assert.Empty(taxed.Audit.Violations);
    }

    [Fact]
    public void SetTaxRate_ChangesAccrualFromTheSameTick()
    {
        Simulation low = Create(3, 2, 1);
        Simulation high = Create(3, 2, 1);
        Run(low, new SetTaxRateCommand(1, 1, 0));
        Run(high, new SetTaxRateCommand(1, 1, 4000));
        Assert.Equal(0, low.Countries()[0].TaxBasisPoints);
        Assert.Equal(4000, high.Countries()[0].TaxBasisPoints);
        Assert.True(high.Countries()[0].Treasury > low.Countries()[0].Treasury);
        Assert.Equal(low.Countries()[1], high.Countries()[1]);
    }

    [Theory]
    [InlineData(1, 1, 0, SimReject.None)]
    [InlineData(1, 1, 4000, SimReject.None)]
    [InlineData(1, 1, -1, SimReject.OutOfRange)]
    [InlineData(1, 1, 4001, SimReject.OutOfRange)]
    [InlineData(1, 2, 100, SimReject.NotAuthorized)]
    [InlineData(2, 1, 100, SimReject.NotAuthorized)]
    [InlineData(0, 3, 100, SimReject.UnknownController)]
    [InlineData(-1, 3, 100, SimReject.UnknownController)]
    [InlineData(1, 4, 100, SimReject.UnknownTarget)]
    [InlineData(1, 0, 100, SimReject.UnknownTarget)]
    [InlineData(1, -5, 100, SimReject.UnknownTarget)]
    public void Validate_ReturnsExplicitReason(int issuer, int country, int bp, SimReject expected)
    {
        Simulation sim = Create(1, 3, 1);
        Assert.Equal(expected, sim.Validate(new SetTaxRateCommand(issuer, country, bp)));
    }

    [Fact]
    public void Validate_DoesNotChangeState()
    {
        Simulation sim = Create(1, 3, 1);
        ulong before = sim.StateHash();
        sim.Validate(new SetTaxRateCommand(1, 1, 2000));
        Assert.Equal(before, sim.StateHash());
    }

    [Fact]
    public void RejectedCommand_LeavesStateIdenticalToNoCommand()
    {
        Simulation with = Create(9, 3, 1);
        Simulation without = Create(9, 3, 1);
        SimReject[] outcomes = Run(with, new SetTaxRateCommand(1, 2, 100), new SetTaxRateCommand(1, 1, 99999));
        Run(without);
        Assert.Equal(new[] { SimReject.NotAuthorized, SimReject.OutOfRange }, outcomes);
        Assert.Equal(without.StateHash(), with.StateHash());
    }

    [Fact]
    public void Commands_ApplyInGivenOrder_LastWins()
    {
        Simulation sim = Create(1, 2, 1);
        Run(sim, new SetTaxRateCommand(1, 1, 100), new SetTaxRateCommand(1, 1, 300));
        Assert.Equal(300, sim.Countries()[0].TaxBasisPoints);
    }

    [Fact]
    public void Countries_ReturnsCopiesThatLaterTicksDoNotChange()
    {
        Simulation sim = Create(1, 2, 1);
        ImmutableArray<CountryInfo> early = sim.Countries();
        Money treasury = early[0].Treasury;
        Run(sim);
        Assert.Equal(treasury, early[0].Treasury);
        Assert.NotEqual(treasury, sim.Countries()[0].Treasury);
    }

    [Fact]
    public void Validate_UnknownCommandType_IsUnsupported()
    {
        Assert.Equal(SimReject.UnsupportedCommand, Create().Validate(new UnknownCommand(1)));
    }

    private sealed record UnknownCommand(int Issuer) : SimCommand(Issuer);
}
