using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Imperium.Api;
using Imperium.Host;
using Imperium.Host.AI;

namespace Imperium.Host.Tests;

public sealed class AIControllerTests
{
    private static SimHost NewHost() => new(new NewWorldOptions(42, 4, ImmutableArray.Create(new ControllerId(1), new ControllerId(2))));

    [Fact]
    public void AIController_IsRegisteredAndGrantedByTheExistingHostSetup()
    {
        SimHost host = NewHost();
        Assert.Contains(host.Server.Controllers, controller => controller.Id == new ControllerId(3) && controller.Kind == ControllerKind.Ai);
        Assert.Contains(host.Server.Grants, grant => grant.Controller == new ControllerId(3) && grant.Country == new CountryId(3) && grant.Permissions == Permission.Sovereign);
    }

    [Fact]
    public void AIController_ReceivesOnlyItsOwnBoundedObservation()
    {
        SimHost host = NewHost();
        var policy = new CapturePolicy();
        var ai = new AIController(host, new ControllerId(3), new CountryId(3), policy);
        AIDecision decision = ai.Decide();

        Assert.Equal(new ControllerId(3), policy.Observation!.Controller);
        Assert.Equal(new CountryId(3), policy.Observation.Country);
        Assert.Equal(ControlRelation.Self, policy.Observation.OwnCountry.Control);
        Assert.Null(decision.ProposedCommand);
        Assert.DoesNotContain(typeof(ServerSnapshot), typeof(AIObservation).GetProperties().Select(p => p.PropertyType));
        Assert.DoesNotContain(typeof(WorldSnapshot), typeof(AIObservation).GetProperties().Select(p => p.PropertyType));
    }

    [Fact]
    public void TaxPolicy_IsDeterministicAndUsesTheConfiguredLimit()
    {
        SimHost firstHost = NewHost();
        SimHost secondHost = NewHost();
        var first = new AIController(firstHost, new ControllerId(3), new CountryId(3), new TaxPolicyAI(1800));
        var second = new AIController(secondHost, new ControllerId(3), new CountryId(3), new TaxPolicyAI(1800));

        Assert.Equal(first.Decide(), second.Decide());
        Assert.Equal(1800, Assert.IsType<SetTaxRate>(first.Decide().ProposedCommand).BasisPoints);
        Assert.Throws<ArgumentOutOfRangeException>(() => new TaxPolicyAI(Limits.MaxTaxBasisPoints + 1));
    }

    [Fact]
    public void TaxPolicyDoesNotSubmitWhenTheRateIsAlreadyCorrect()
    {
        SimHost host = NewHost();
        var ai = new AIController(host, new ControllerId(3), new CountryId(3), new TaxPolicyAI(1000));

        Assert.Null(ai.SubmitDecision());
        Assert.Empty(host.CommandLog);
        Assert.Empty(host.DrainResults());
    }

    [Fact]
    public void AICommandUsesNormalHostValidationAndCommandLog()
    {
        SimHost host = NewHost();
        var ai = new AIController(host, new ControllerId(3), new CountryId(3), new TaxPolicyAI(1800));

        long request = Assert.IsType<long>(ai.SubmitDecision());
        host.Advance(1);

        Assert.Contains(host.CommandLog, entry => entry.RequestId == request && entry.Command is SetTaxRate);
        Assert.Equal(1800, host.Server.World.Countries[2].TaxBasisPoints);
        Assert.Contains(host.DrainResults(), result => result.RequestId == request && result.Accepted);
    }

    [Fact]
    public void UnauthorizedPolicyProposalIsRejectedAndCannotMutateAnotherCountry()
    {
        SimHost host = NewHost();
        var ai = new AIController(host, new ControllerId(3), new CountryId(3), new UnauthorizedPolicy());

        long request = Assert.IsType<long>(ai.SubmitDecision());
        host.Advance(1);

        Assert.Contains(host.DrainResults(), result => result.RequestId == request && result.Reason == Reject.NotAuthorized);
        Assert.Empty(host.CommandLog);
        Assert.Equal(1000, host.Server.World.Countries[0].TaxBasisPoints);
    }

    [Fact]
    public void TwoAIControllersUseSeparateGrantsAndCountries()
    {
        SimHost host = NewHost();
        var first = new AIController(host, new ControllerId(3), new CountryId(3), new TaxPolicyAI(1700));
        var second = new AIController(host, new ControllerId(4), new CountryId(4), new TaxPolicyAI(1900));

        first.SubmitDecision();
        second.SubmitDecision();
        host.Advance(1);

        Assert.Equal(1700, host.Server.World.Countries[2].TaxBasisPoints);
        Assert.Equal(1900, host.Server.World.Countries[3].TaxBasisPoints);
        Assert.Equal(ControlRelation.Self, host.SnapshotFor(new ControllerId(3)).Countries[2].Control);
        Assert.Equal(ControlRelation.Self, host.SnapshotFor(new ControllerId(4)).Countries[3].Control);
    }

    [Fact]
    public void ReplayUsesRecordedCommandWithoutInvokingAI()
    {
        SimHost live = NewHost();
        var policy = new CountingPolicy();
        var ai = new AIController(live, new ControllerId(3), new CountryId(3), policy);
        ai.SubmitDecision();
        live.Advance(3);
        Assert.Equal(1, policy.Calls);

        SimHost replay = NewHost();
        foreach (LoggedCommand entry in live.CommandLog)
        {
            if (replay.Tick < entry.Tick) replay.Advance((int)(entry.Tick - replay.Tick));
            replay.Replay(entry);
        }
        replay.Advance((int)(live.Tick - replay.Tick));

        Assert.Equal(live.Server.World.StateHash, replay.Server.World.StateHash);
    }

    [Fact]
    public void AIControllerDependsOnISimHostRatherThanSimulationInternals()
    {
        Assert.Contains(typeof(ISimHost), typeof(AIController).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Select(field => field.FieldType));
        Assert.DoesNotContain(typeof(Imperium.Sim.Simulation), typeof(AIController).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Select(field => field.FieldType));
        Assert.DoesNotContain(nameof(SimHost.SubmitSystem), typeof(IAIController).GetMethods().Select(method => method.Name));
    }

    private sealed class CapturePolicy : IAIDecisionPolicy
    {
        public AIObservation? Observation { get; private set; }

        public AIDecision Decide(AIObservation observation)
        {
            Observation = observation;
            return new AIDecision(observation.Controller, observation.Country, null, "capture");
        }
    }

    private sealed class UnauthorizedPolicy : IAIDecisionPolicy
    {
        public AIDecision Decide(AIObservation observation) => new(
            observation.Controller,
            observation.Country,
            new SetTaxRate(observation.Controller, new CountryId(1), 1800),
            "attempt-cross-country-command");
    }

    private sealed class CountingPolicy : IAIDecisionPolicy
    {
        public int Calls { get; private set; }

        public AIDecision Decide(AIObservation observation)
        {
            Calls++;
            return new TaxPolicyAI(1800).Decide(observation);
        }
    }
}
