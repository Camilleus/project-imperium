using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client;

/// <summary>
/// The only way the client talks to the simulation: it owns the in-process authoritative host, converts frame time to tick counts
/// (wall-clock stays out of the sim) and forwards player commands through <see cref="ISimHost.Submit"/>. It never reads or mutates simulation state.
/// </summary>
public partial class HostBridge : Node
{
    private ISimHost? _host;
    private SimHost? _authoritative;

    public event Action<WorldSnapshot>? SnapshotChanged;

    public event Action<CommandResult>? ResultReceived;

    public SimClock Clock { get; } = new();

    public ControllerId Player { get; } = new(1);

    public CountryId PlayerCountry { get; private set; } = new(1);

    public WorldSnapshot Snapshot => _host?.SnapshotFor(Player) ?? throw new InvalidOperationException("No game is running");

    public bool Running => _host is not null;

    /// <summary>Read-only history of the running game.</summary>
    public IHistoryBrowser History => _host?.History ?? throw new InvalidOperationException("No game is running");

    public void StartNewGame(ulong seed, int countries = 4, int playerCountry = 1)
    {
        var host = new SimHost(new NewWorldOptions(seed, countries, ImmutableArray.Create(Player)));
        PlayerCountry = new CountryId(playerCountry);
        if (playerCountry != 1)
        {
            host.SubmitSystem(new RevokeControl(Player, new CountryId(1)));
            foreach (GrantView grant in host.Server.Grants)
            {
                if (grant.Country == PlayerCountry) host.SubmitSystem(new RevokeControl(grant.Controller, PlayerCountry));
            }
            host.SubmitSystem(new GrantControl(Player, PlayerCountry, Permission.Sovereign));
            host.Advance(1);
            host.DrainResults();
        }
        _host = host;
        _authoritative = host;
        Clock.Pause();
        SnapshotChanged?.Invoke(_host.SnapshotFor(Player));
    }

    /// <summary>Writes the running game to <paramref name="path"/> in the versioned save format.</summary>
    public void Save(string path)
    {
        if (_authoritative is null) throw new InvalidOperationException("No game is running");
        System.IO.File.WriteAllText(path, SaveGame.Save(_authoritative));
    }

    /// <summary>Replaces the running game with the one in <paramref name="path"/>. Throws <see cref="SaveException"/> and keeps the current game when the file is not loadable.</summary>
    public void Load(string path)
    {
        SimHost host = SaveGame.Load(System.IO.File.ReadAllText(path));
        foreach (CountryView country in host.SnapshotFor(Player).Countries)
        {
            if (country.Control == ControlRelation.Self) PlayerCountry = country.Id;
        }
        _host = host;
        _authoritative = host;
        Clock.Pause();
        SnapshotChanged?.Invoke(host.SnapshotFor(Player));
    }

    public long Submit(ControllerCommand command)
    {
        if (_host is null) throw new InvalidOperationException("No game is running");
        long id = _host.Submit(command);
        Publish();
        return id;
    }

    public void Step(int ticks)
    {
        if (_host is null || ticks < 1) return;
        _host.Advance(ticks);
        Publish();
        SnapshotChanged?.Invoke(_host.SnapshotFor(Player));
    }

    public override void _Process(double delta)
    {
        if (_host is null) return;
        int ticks = Clock.Consume(delta);
        if (ticks > 0) Step(ticks);
    }

    private void Publish()
    {
        if (_host is null) return;
        IReadOnlyList<CommandResult> results = _host.DrainResults();
        foreach (CommandResult result in results) ResultReceived?.Invoke(result);
    }
}
