using System.Collections.Immutable;
using System.Linq;
using Imperium.Sim;

namespace Imperium.Sim.Tests;

public class ControllerTests
{
    // Players [1]: controller 1 (human) -> country 1; AI controllers 2 and 3 -> countries 2 and 3.
    private static Simulation Create(ulong seed = 42, int countries = 3, params int[] players) =>
        Simulation.Create(new WorldParams(seed, countries, (players.Length == 0 ? new[] { 1 } : players).ToImmutableArray()));

    private static SimReject Single(Simulation sim, SimInput input) => sim.RunTick(new[] { input })[0];

    [Fact]
    public void HumanController_IsAuthorizedOnItsCountry()
    {
        Simulation sim = Create();
        Assert.Equal(SimReject.None, sim.Validate(new SetTaxRateCommand(1, 1, 2000)));
        Assert.Equal(SimReject.None, Single(sim, new SetTaxRateCommand(1, 1, 2000)));
        Assert.Equal(2000, sim.Countries()[0].TaxBasisPoints);
    }

    [Fact]
    public void AiController_UsesTheSameValidatedPathAsHumans()
    {
        Simulation sim = Create();
        Assert.Equal(new[] { ControllerKind.Human, ControllerKind.Ai, ControllerKind.Ai }, sim.Controllers().Select(c => c.Kind));
        Assert.Equal(SimReject.None, Single(sim, new SetTaxRateCommand(2, 2, 1500)));
        Assert.Equal(SimReject.OutOfRange, Single(sim, new SetTaxRateCommand(3, 3, 4001)));
        Assert.Equal(1500, sim.Countries()[1].TaxBasisPoints);
        Assert.Equal(1000, sim.Countries()[2].TaxBasisPoints);
    }

    [Theory]
    [InlineData(1, 2, SimReject.NotAuthorized)]
    [InlineData(2, 1, SimReject.NotAuthorized)]
    [InlineData(3, 2, SimReject.NotAuthorized)]
    [InlineData(99, 1, SimReject.UnknownController)]
    [InlineData(0, 1, SimReject.UnknownController)]
    [InlineData(-1, 1, SimReject.UnknownController)]
    [InlineData(1, 9, SimReject.UnknownTarget)]
    public void UnauthorizedCommand_FailsDeterministically_AndChangesNothing(int issuer, int country, SimReject expected)
    {
        Simulation sim = Create();
        Simulation control = Create();
        Assert.Equal(expected, Single(sim, new SetTaxRateCommand(issuer, country, 2000)));
        control.RunTick(System.Array.Empty<SimInput>());
        Assert.Equal(control.StateHash(), sim.StateHash());
    }

    [Fact]
    public void Authorization_IsCheckedBeforeRuleValidation()
    {
        Simulation sim = Create();
        Assert.Equal(SimReject.NotAuthorized, sim.Validate(new SetTaxRateCommand(2, 1, 999_999)));
    }

    [Fact]
    public void OneController_CanControlSeveralCountries_WhenGranted()
    {
        Simulation sim = Create();
        Assert.Equal(SimReject.NotAuthorized, sim.Validate(new SetTaxRateCommand(1, 2, 700)));
        Assert.Equal(SimReject.None, Single(sim, new GrantControlCommand(1, 2, Permissions.Sovereign)));
        Assert.Equal(SimReject.None, Single(sim, new GrantControlCommand(1, 3, Permissions.Sovereign)));
        Assert.Equal(SimReject.None, Single(sim, new SetTaxRateCommand(1, 1, 100)));
        Assert.Equal(SimReject.None, Single(sim, new SetTaxRateCommand(1, 2, 200)));
        Assert.Equal(SimReject.None, Single(sim, new SetTaxRateCommand(1, 3, 300)));
        Assert.Equal(new[] { 100, 200, 300 }, sim.Countries().Select(c => c.TaxBasisPoints));
        Assert.Equal(2, sim.Grants().Count(g => g.Controller == 1 && g.CountryId != 1));
    }

    [Fact]
    public void ChangingTheController_DoesNotChangeEconomicOwnership()
    {
        Simulation sim = Create();
        ImmutableArray<int> owners = sim.World().Provinces.Select(p => p.Owner).ToImmutableArray();
        sim.RunTick(System.Array.Empty<SimInput>());
        CountryInfo before = sim.Countries()[1];

        Assert.Equal(SimReject.None, Single(sim, new RevokeControlCommand(2, 2)));
        Assert.Equal(SimReject.None, Single(sim, new GrantControlCommand(1, 2, Permissions.Sovereign)));

        Assert.Equal(owners.ToArray(), sim.World().Provinces.Select(p => p.Owner).ToArray());
        CountryInfo after = sim.Countries()[1];
        Assert.Equal(before.Name, after.Name);
        Assert.Equal(before.TaxBasisPoints, after.TaxBasisPoints);
        Assert.True(after.Treasury >= before.Treasury);
        Assert.Equal(SimReject.NotAuthorized, sim.Validate(new SetTaxRateCommand(2, 2, 100)));
        Assert.Equal(SimReject.None, sim.Validate(new SetTaxRateCommand(1, 2, 100)));
    }

    [Fact]
    public void RevokedCountry_IsUncontrolled_AndCommandsOnItAreRejected()
    {
        Simulation sim = Create();
        Assert.Equal(SimReject.None, Single(sim, new RevokeControlCommand(2, 2)));
        Assert.DoesNotContain(sim.Grants(), g => g.CountryId == 2);
        Assert.Equal(SimReject.NotAuthorized, sim.Validate(new SetTaxRateCommand(2, 2, 100)));
    }

    [Fact]
    public void SystemCommands_AreValidatedAgainstState()
    {
        Simulation sim = Create();
        Assert.Equal(SimReject.Conflict, sim.Validate(new RegisterControllerCommand(2, ControllerKind.Human)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new RegisterControllerCommand(0, ControllerKind.Human)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new RegisterControllerCommand(10, (ControllerKind)77)));
        Assert.Equal(SimReject.UnknownController, sim.Validate(new GrantControlCommand(10, 1, Permissions.Sovereign)));
        Assert.Equal(SimReject.UnknownTarget, sim.Validate(new GrantControlCommand(1, 9, Permissions.Sovereign)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new GrantControlCommand(2, 1, Permissions.None)));
        Assert.Equal(SimReject.OutOfRange, sim.Validate(new GrantControlCommand(2, 1, (Permissions)64)));
        Assert.Equal(SimReject.Conflict, sim.Validate(new GrantControlCommand(1, 1, Permissions.Sovereign)));
        Assert.Equal(SimReject.UnknownTarget, sim.Validate(new RevokeControlCommand(1, 2)));
    }

    [Fact]
    public void ControllerCommands_AndSystemCommands_AreDistinctTypes()
    {
        Assert.False(typeof(SimSystemCommand).IsAssignableFrom(typeof(SimCommand)));
        Assert.False(typeof(SimCommand).IsAssignableFrom(typeof(SimSystemCommand)));
        Assert.DoesNotContain(typeof(SimSystemCommand).GetProperties(), p => p.Name == "Issuer");
    }

    [Fact]
    public void ControllerChanges_AreDeterministic_AndOrderOfRegistrationDoesNotMatter()
    {
        Simulation a = Create();
        Simulation b = Create();
        a.RunTick(new SimInput[] { new RegisterControllerCommand(20, ControllerKind.Human), new RegisterControllerCommand(10, ControllerKind.Ai), new GrantControlCommand(20, 1, Permissions.Sovereign) });
        b.RunTick(new SimInput[] { new RegisterControllerCommand(10, ControllerKind.Ai), new RegisterControllerCommand(20, ControllerKind.Human), new GrantControlCommand(20, 1, Permissions.Sovereign) });
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.Controllers().ToArray(), b.Controllers().ToArray());

        Simulation c = Create();
        c.RunTick(System.Array.Empty<SimInput>());
        Assert.NotEqual(a.StateHash(), c.StateHash());
    }

    [Fact]
    public void ControlState_IsPartOfTheStateHash()
    {
        Simulation baseline = Create();
        Simulation moved = Create();
        baseline.RunTick(System.Array.Empty<SimInput>());
        moved.RunTick(new SimInput[] { new RevokeControlCommand(2, 2), new GrantControlCommand(1, 2, Permissions.Sovereign) });
        Assert.NotEqual(baseline.StateHash(), moved.StateHash());

        Simulation otherPlayerIds = Create(42, 3, 5);
        otherPlayerIds.RunTick(System.Array.Empty<SimInput>());
        Assert.NotEqual(baseline.StateHash(), otherPlayerIds.StateHash());
    }

    [Fact]
    public void Replay_OfTheSameInputs_ReproducesTheHash()
    {
        SimInput[][] script =
        {
            new SimInput[] { new SetTaxRateCommand(2, 2, 300) },
            new SimInput[] { new RegisterControllerCommand(30, ControllerKind.Human), new GrantControlCommand(30, 3, Permissions.Sovereign) },
            new SimInput[] { new RevokeControlCommand(3, 3), new SetTaxRateCommand(30, 3, 800), new SetTaxRateCommand(3, 3, 900) },
        };
        Simulation a = Create();
        Simulation b = Create();
        foreach (SimInput[] tick in script) { a.RunTick(tick); b.RunTick(tick); }
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(800, a.Countries()[2].TaxBasisPoints);
    }
}
