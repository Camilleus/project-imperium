using System.Collections.Immutable;
using Godot;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Client;

/// <summary>Boot smoke: starts the in-process host, submits a command, advances 30 ticks and prints the result. Exit code 0 only if the snapshot reflects the command.</summary>
public partial class Main : Node
{
    public override void _Ready()
    {
        var player = new PlayerId(1);
        ISimHost host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(player)));
        host.Submit(new SetTaxRate(player, new CountryId(1), 2500));
        host.Advance(30);

        WorldSnapshot snapshot = host.Snapshot;
        bool ok = snapshot.Tick == 30 && snapshot.Countries[0].TaxBasisPoints == 2500;
        GD.Print($"IMPERIUM_SMOKE {(ok ? "OK" : "FAIL")} tick={snapshot.Tick} date={snapshot.Year}-{snapshot.Month:D2}-{snapshot.Day:D2} hash={snapshot.StateHash:x16} runtime={System.Environment.Version}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
