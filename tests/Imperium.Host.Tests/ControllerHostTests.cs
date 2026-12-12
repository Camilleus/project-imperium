using System;
using System.Collections;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

public class ControllerHostTests
{
    private static readonly ControllerId P1 = new(1);
    private static readonly ControllerId P2 = new(2);

    // Controllers 1 and 2 are human (countries 1 and 2); AI controllers 3 and 4 hold countries 3 and 4.
    private static SimHost NewHost(ulong seed = 42) => new(new NewWorldOptions(seed, 4, ImmutableArray.Create(P1, P2)));

    [Fact]
    public void ViewerSnapshots_ShowControlRelativeToTheViewer()
    {
        SimHost host = NewHost();
        Assert.Equal(new[] { ControlRelation.Self, ControlRelation.Human, ControlRelation.Ai, ControlRelation.Ai }, host.SnapshotFor(P1).Countries.Select(c => c.Control));
        Assert.Equal(new[] { ControlRelation.Human, ControlRelation.Self, ControlRelation.Ai, ControlRelation.Ai }, host.SnapshotFor(P2).Countries.Select(c => c.Control));
        Assert.Equal(new[] { ControlRelation.Human, ControlRelation.Human, ControlRelation.Self, ControlRelation.Ai }, host.SnapshotFor(new ControllerId(3)).Countries.Select(c => c.Control));
        Assert.Equal(P1, host.SnapshotFor(P1).Viewer);
    }

    [Fact]
    public void ServerView_IsDistinctFromPlayerViews()
    {
        SimHost host = NewHost();
        Assert.Null(host.Server.World.Viewer);
        Assert.DoesNotContain(host.Server.World.Countries, c => c.Control == ControlRelation.Self);
        Assert.Equal(4, host.Server.Controllers.Length);
        Assert.Equal(4, host.Server.Grants.Length);
        Assert.NotEqual(host.Server.World.Countries, host.SnapshotFor(P1).Countries);
    }

    [Fact]
    public void ViewerSnapshots_CarryTheSameWorldContent_InM1()
    {
        SimHost host = NewHost();
        WorldSnapshot a = host.SnapshotFor(P1);
        WorldSnapshot b = host.SnapshotFor(P2);
        Assert.Equal(a.StateHash, b.StateHash);
        Assert.Equal(a.Identity, b.Identity);
        Assert.Equal(a.Provinces, b.Provinces);
        Assert.Equal(a.Countries.Select(c => (c.Id, c.TreasuryMilli, c.TaxBasisPoints)), b.Countries.Select(c => (c.Id, c.TreasuryMilli, c.TaxBasisPoints)));
    }

    [Fact]
    public void UnregisteredViewer_IsRefused()
    {
        SimHost host = NewHost();
        Assert.Throws<ArgumentException>(() => host.SnapshotFor(new ControllerId(99)));
        Assert.Throws<ArgumentException>(() => host.SnapshotFor(new ControllerId(0)));
    }

    [Fact]
    public void PlayerView_ExposesNoControllerIdsOtherThanTheViewer()
    {
        var visited = new System.Collections.Generic.HashSet<Type>();
        var offenders = new System.Collections.Generic.List<string>();
        Walk(typeof(WorldSnapshot), "WorldSnapshot", visited, offenders);
        Assert.Equal(new[] { "WorldSnapshot.Viewer" }, offenders);
    }

    private static void Walk(Type type, string path, System.Collections.Generic.HashSet<Type> visited, System.Collections.Generic.List<string> offenders)
    {
        Type t = Nullable.GetUnderlyingType(type) ?? type;
        if (t == typeof(ControllerId) || t == typeof(GrantView) || t == typeof(ControllerView) || t == typeof(ServerSnapshot))
        {
            offenders.Add(path);
            return;
        }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ImmutableArray<>))
        {
            Walk(t.GetGenericArguments()[0], path + "[]", visited, offenders);
            return;
        }
        if (t.Assembly != typeof(WorldSnapshot).Assembly || !visited.Add(t)) return;
        foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Walk(p.PropertyType, path + "." + p.Name, visited, offenders);
        }
    }

    [Fact]
    public void ISimHost_OffersNoServerViewAndNoSystemCommands()
    {
        MethodInfo[] methods = typeof(ISimHost).GetMethods();
        foreach (MethodInfo m in methods)
        {
            Assert.NotEqual(typeof(ServerSnapshot), m.ReturnType);
            Assert.DoesNotContain(m.GetParameters(), p => typeof(SystemCommand).IsAssignableFrom(p.ParameterType) || p.ParameterType == typeof(Command));
        }
        Assert.DoesNotContain(typeof(ISimHost).GetProperties(), p => p.PropertyType == typeof(ServerSnapshot));
        Assert.Contains(methods, m => m.Name == nameof(ISimHost.Submit) && m.GetParameters().Single().ParameterType == typeof(ControllerCommand));
    }

    [Fact]
    public void AiController_CommandsThroughSubmit_AreLoggedAndReplayable()
    {
        SimHost live = NewHost();
        var ai = new ControllerId(3);
        long ok = live.Submit(new SetTaxRate(ai, new CountryId(3), 1800));
        long denied = live.Submit(new SetTaxRate(ai, new CountryId(1), 1800));
        live.Advance(5);

        Assert.Equal(Reject.NotAuthorized, live.DrainResults().Single(r => r.RequestId == denied).Reason);
        Assert.Equal(1800, live.Server.World.Countries[2].TaxBasisPoints);
        Assert.Equal(ok, Assert.Single(live.CommandLog).RequestId);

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
    public void SystemCommands_AreLoggedAndControllerChangesReplayDeterministically()
    {
        SimHost live = NewHost();
        live.Advance(3);
        live.SubmitSystem(new RevokeControl(new ControllerId(3), new CountryId(3)));
        live.SubmitSystem(new RegisterController(new ControllerId(10), ControllerKind.Human));
        live.SubmitSystem(new GrantControl(new ControllerId(10), new CountryId(3), Permission.Sovereign));
        long late = live.Submit(new SetTaxRate(P1, new CountryId(2), 100));
        live.Advance(1);
        live.Submit(new SetTaxRate(new ControllerId(10), new CountryId(3), 2200));
        live.Submit(new SetTaxRate(new ControllerId(3), new CountryId(3), 5));
        live.Advance(10);

        Assert.Equal(Reject.NotAuthorized, live.DrainResults().Single(r => r.RequestId == late).Reason);
        Assert.Equal(2200, live.Server.World.Countries[2].TaxBasisPoints);
        Assert.Equal(new[] { typeof(RevokeControl), typeof(RegisterController), typeof(GrantControl), typeof(SetTaxRate) }, live.CommandLog.Select(e => e.Command.GetType()));
        Assert.Equal(ControlRelation.Human, live.Server.World.Countries[2].Control);

        SimHost replay = NewHost();
        foreach (LoggedCommand entry in live.CommandLog)
        {
            if (replay.Tick < entry.Tick) replay.Advance((int)(entry.Tick - replay.Tick));
            replay.Replay(entry);
        }
        replay.Advance((int)(live.Tick - replay.Tick));
        Assert.Equal(live.Server.World.StateHash, replay.Server.World.StateHash);
        Assert.Equal(live.Server.Grants.ToArray(), replay.Server.Grants.ToArray());
    }
}

public class HostIdentityTests
{
    private static readonly ImmutableArray<ControllerId> Players = ImmutableArray.Create(new ControllerId(1));

    [Fact]
    public void Snapshot_CarriesTheSimulationIdentity()
    {
        var host = new SimHost(new NewWorldOptions(42, 4, Players));
        WorldIdentityView id = host.SnapshotFor(new ControllerId(1)).Identity;
        Assert.Equal(("historical", "m1-default", "historical.mvp", 1), (id.WorldKey, id.ScenarioKey, id.RulesetKey, id.RulesetVersion));
        Assert.NotEqual(0UL, id.ManifestHash);
        Assert.Equal(id, host.Server.World.Identity);
    }

    [Fact]
    public void UnknownRulesetKey_IsRefused_AndKnownKeyIsAccepted()
    {
        Assert.Throws<ArgumentException>(() => new SimHost(new NewWorldOptions(42, 4, Players, "no.such.ruleset")));
        var host = new SimHost(new NewWorldOptions(42, 4, Players, "historical.mvp"));
        Assert.Equal(new SimHost(new NewWorldOptions(42, 4, Players)).Server.World.StateHash, host.Server.World.StateHash);
    }
}
