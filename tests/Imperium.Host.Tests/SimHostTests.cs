using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

public class SimHostTests
{
    private static readonly ControllerId P1 = new(1);

    private static SimHost NewHost(ulong seed = 42, int countries = 4) =>
        new(new NewWorldOptions(seed, countries, ImmutableArray.Create(P1)));

    [Fact]
    public void NewWorld_HasInitialSnapshotWithStableIds()
    {
        SimHost host = NewHost();
        WorldSnapshot s = host.Server.World;
        Assert.Equal(0, s.Tick);
        Assert.Equal((1, 1, 1), (s.Year, s.Month, s.Day));
        Assert.Equal(new[] { 1, 2, 3, 4 }, s.Countries.Select(c => c.Id.Value));
        Assert.Equal(ControlRelation.Human, s.Countries[0].Control);
        Assert.All(s.Countries.Skip(1), c => Assert.Equal(ControlRelation.Ai, c.Control));
    }

    [Fact]
    public void Command_SubmittedValidatedExecutedAndVisibleInSnapshot()
    {
        SimHost host = NewHost();
        long request = host.Submit(new SetTaxRate(P1, new CountryId(1), 2500));

        Assert.Equal(1000, host.Server.World.Countries[0].TaxBasisPoints);
        Assert.Empty(host.DrainResults());

        host.Advance(1);

        Assert.Equal(2500, host.Server.World.Countries[0].TaxBasisPoints);
        CommandResult result = Assert.Single(host.DrainResults());
        Assert.Equal(new CommandResult(request, Reject.None, 0), result);
        Assert.True(result.Accepted);
        Assert.Equal(1, host.Server.World.Tick);
    }

    [Fact]
    public void HigherTaxRate_GrowsTreasuryFaster()
    {
        SimHost baseline = NewHost();
        SimHost raised = NewHost();
        raised.Submit(new SetTaxRate(P1, new CountryId(1), 3000));
        baseline.Advance(30);
        raised.Advance(30);
        Assert.True(raised.Server.World.Countries[0].TreasuryMilli > baseline.Server.World.Countries[0].TreasuryMilli);
        Assert.Equal(baseline.Server.World.Countries[1], raised.Server.World.Countries[1]);
    }

    [Theory]
    [InlineData(1, 1, 5000, Reject.OutOfRange)]
    [InlineData(1, 1, -1, Reject.OutOfRange)]
    [InlineData(1, 2, 100, Reject.NotAuthorized)]
    [InlineData(2, 1, 100, Reject.NotAuthorized)]
    [InlineData(0, 1, 100, Reject.UnknownController)]
    [InlineData(1, 99, 100, Reject.UnknownTarget)]
    public void InvalidCommand_IsRejectedAtSubmitWithReason_AndNeverChangesState(int issuer, int country, int bp, Reject expected)
    {
        SimHost host = NewHost();
        SimHost control = NewHost();
        long request = host.Submit(new SetTaxRate(new ControllerId(issuer), new CountryId(country), bp));

        CommandResult result = Assert.Single(host.DrainResults());
        Assert.Equal(new CommandResult(request, expected, 0), result);
        Assert.False(result.Accepted);

        host.Advance(5);
        control.Advance(5);
        Assert.Empty(host.DrainResults());
        Assert.Empty(host.CommandLog);
        Assert.Equal(control.Server.World, host.Server.World, SnapshotComparer.Instance);
    }

    [Fact]
    public void UnsupportedCommandType_IsRejected()
    {
        SimHost host = NewHost();
        long request = host.Submit(new Mystery(P1));
        Assert.Equal(new CommandResult(request, Reject.UnsupportedCommand, 0), Assert.Single(host.DrainResults()));
    }

    [Fact]
    public void RequestIds_AreStrictlyIncreasing_AndEveryRequestGetsExactlyOneResult()
    {
        SimHost host = NewHost();
        var ids = new List<long>
        {
            host.Submit(new SetTaxRate(P1, new CountryId(1), 100)),
            host.Submit(new SetTaxRate(P1, new CountryId(2), 100)),
            host.Submit(new SetTaxRate(P1, new CountryId(1), 200)),
        };
        host.Advance(2);
        Assert.Equal(ids.OrderBy(i => i), ids);
        Assert.Equal(ids.Distinct().Count(), ids.Count);
        Assert.Equal(ids.ToArray(), host.DrainResults().Select(r => r.RequestId).OrderBy(i => i).ToArray());
        Assert.Empty(host.DrainResults());
    }

    [Fact]
    public void SameTickCommands_ExecuteInRequestOrder()
    {
        SimHost host = NewHost();
        host.Submit(new SetTaxRate(P1, new CountryId(1), 100));
        host.Submit(new SetTaxRate(P1, new CountryId(1), 300));
        host.Submit(new SetTaxRate(P1, new CountryId(1), 200));
        host.Advance(1);
        Assert.Equal(200, host.Server.World.Countries[0].TaxBasisPoints);
        Assert.Equal(new long[] { 1, 2, 3 }, host.CommandLog.Select(l => l.RequestId).ToArray());
    }

    [Fact]
    public void Advance_RejectsNonPositiveTicks_AndSubmitRejectsNull()
    {
        SimHost host = NewHost();
        Assert.Throws<ArgumentOutOfRangeException>(() => host.Advance(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => host.Advance(-3));
        Assert.Throws<ArgumentNullException>(() => host.Submit(null!));
    }

    [Fact]
    public void Snapshot_IsImmutable_AndReplacedNotMutated()
    {
        SimHost host = NewHost();
        WorldSnapshot before = host.Server.World;
        long treasury = before.Countries[0].TreasuryMilli;
        host.Submit(new SetTaxRate(P1, new CountryId(1), 4000));
        host.Advance(10);

        Assert.NotSame(before, host.Server.World);
        Assert.Equal(0, before.Tick);
        Assert.Equal(treasury, before.Countries[0].TreasuryMilli);
        Assert.Equal(1000, before.Countries[0].TaxBasisPoints);
        Assert.Same(host.Server.World, host.Server.World);
    }

    [Fact]
    public void SameSeedAndCommands_ProduceTheSameHash_DifferentCommandsDiffer()
    {
        SimHost a = Scripted(7, 3000);
        SimHost b = Scripted(7, 3000);
        SimHost c = Scripted(7, 3001);
        SimHost d = Scripted(8, 3000);
        Assert.Equal(a.Server.World.StateHash, b.Server.World.StateHash);
        Assert.NotEqual(a.Server.World.StateHash, c.Server.World.StateHash);
        Assert.NotEqual(a.Server.World.StateHash, d.Server.World.StateHash);
    }

    [Fact]
    public void CommandLog_Replay_ReproducesTheHash()
    {
        SimHost original = NewHost(11);
        original.Advance(3);
        original.Submit(new SetTaxRate(P1, new CountryId(1), 2200));
        original.Submit(new SetTaxRate(P1, new CountryId(2), 100));
        original.Advance(4);
        original.Submit(new SetTaxRate(P1, new CountryId(1), 400));
        original.Advance(20);

        SimHost replay = NewHost(11);
        foreach (LoggedCommand entry in original.CommandLog)
        {
            if (replay.Tick < entry.Tick) replay.Advance((int)(entry.Tick - replay.Tick));
            replay.Replay(entry);
        }
        replay.Advance((int)(original.Tick - replay.Tick));

        Assert.Equal(2, original.CommandLog.Count);
        Assert.Equal(original.Server.World.StateHash, replay.Server.World.StateHash);
        Assert.Equal(original.Server.World, replay.Server.World, SnapshotComparer.Instance);
    }

    [Fact]
    public void AdvancingInOneCallOrManyCalls_GivesTheSameState()
    {
        SimHost once = NewHost();
        SimHost stepped = NewHost();
        once.Advance(100);
        for (int i = 0; i < 100; i++) stepped.Advance(1);
        Assert.Equal(once.Server.World.StateHash, stepped.Server.World.StateHash);
    }

    [Fact]
    public void ApiLimit_MatchesSimulationLimit()
    {
        Assert.Equal(Limits.MaxTaxBasisPoints, Imperium.Sim.Simulation.MaxTaxBasisPoints);
    }

    private static SimHost Scripted(ulong seed, int bp)
    {
        SimHost host = NewHost(seed);
        host.Advance(5);
        host.Submit(new SetTaxRate(P1, new CountryId(1), bp));
        host.Advance(40);
        return host;
    }

    private sealed record Mystery(ControllerId Issuer) : ControllerCommand(Issuer);

    private sealed class SnapshotComparer : IEqualityComparer<WorldSnapshot>
    {
        public static readonly SnapshotComparer Instance = new();

        public bool Equals(WorldSnapshot? x, WorldSnapshot? y) =>
            x is not null && y is not null && x.Tick == y.Tick && x.Seed == y.Seed && x.StateHash == y.StateHash && x.Countries.SequenceEqual(y.Countries);

        public int GetHashCode(WorldSnapshot obj) => obj.Tick.GetHashCode();
    }
}
