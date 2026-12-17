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
    private Imperium.Host.AI.AIOrchestrator? _ai;

    public event Action<WorldSnapshot>? SnapshotChanged;

    public event Action<CommandResult>? ResultReceived;

    public SimClock Clock { get; } = new();

    /// <summary>The controller this session views the world as: the human in a player session, the Observer in a spectator session.</summary>
    public ControllerId Player { get; private set; } = new(1);

    /// <summary>The country the player rules, or in a spectator session the one currently being watched. Watching grants no control.</summary>
    public CountryId PlayerCountry { get; private set; } = new(1);

    public bool Spectator { get; private set; }

    /// <summary>The pause-on-event threshold; null means never pause for events.</summary>
    public HistoryImportanceLevel? PauseOnEvents { get; set; }

    public event Action<HistoryEventView>? EventPaused;

    public event Action<string>? Faulted;

    public Imperium.Host.AI.OrchestrationStats? AiStats => _ai?.Stats;

    /// <summary>The saved AI configuration in effect, for display and tests.</summary>
    public string AiConfigurationText => _authoritative?.AiConfiguration.Serialize() ?? "none";

    /// <summary>Applied commands, oldest first: in a spectator session these are the AI's decisions.</summary>
    public IReadOnlyList<LoggedCommand> DecisionLog => _authoritative?.CommandLog ?? Array.Empty<LoggedCommand>();

    public WorldSnapshot Snapshot => _host?.SnapshotFor(Player) ?? throw new InvalidOperationException("No game is running");

    public bool Running => _host is not null;

    /// <summary>Read-only history of the running game.</summary>
    public IHistoryBrowser History => _host?.History ?? throw new InvalidOperationException("No game is running");

    public void StartSpectatorGame(ulong seed, int countries = 4)
    {
        var host = new SimHost(new NewWorldOptions(seed, countries, ImmutableArray<ControllerId>.Empty) { Spectator = true });
        Adopt(host);
        PlayerCountry = new CountryId(1);
        Clock.Pause();
        SnapshotChanged?.Invoke(_host!.SnapshotFor(Player));
    }

    /// <summary>Watch another country. Purely a view choice: nothing is sent to the simulation.</summary>
    public void Observe(CountryId country)
    {
        if (!Spectator) throw new InvalidOperationException("Only a spectator session can switch the watched country");
        PlayerCountry = country;
        if (_host is not null) SnapshotChanged?.Invoke(_host.SnapshotFor(Player));
    }

    private void Adopt(SimHost host)
    {
        _host = host;
        _authoritative = host;
        Spectator = host.ObserverController is not null;
        Player = host.ObserverController ?? new ControllerId(1);
        _ai = new Imperium.Host.AI.AIOrchestrator(host);
    }

    /// <param name="aiOpponents">Run the adaptive tax AI for every other country. Off keeps them at their starting policy.</param>
    public void StartNewGame(ulong seed, int countries = 4, int playerCountry = 1, bool aiOpponents = true)
    {
        var host = new SimHost(new NewWorldOptions(seed, countries, ImmutableArray.Create(Player)));
        PlayerCountry = new CountryId(playerCountry);
        if (playerCountry != 1) PlayerSetup.ChooseCountry(host, Player, PlayerCountry);
        if (aiOpponents) host.SetAiConfiguration(Imperium.Host.AI.AIConfiguration.AdaptiveTax());
        Adopt(host);
        Clock.Pause();
        SnapshotChanged?.Invoke(_host!.SnapshotFor(Player));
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
        Adopt(host);
        if (Spectator) PlayerCountry = new CountryId(1);
        else
        {
            foreach (CountryView country in host.SnapshotFor(Player).Countries)
            {
                if (country.Control == ControlRelation.Self) PlayerCountry = country.Id;
            }
        }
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
        long from = _host.Tick;
        try
        {
            if (_ai is not null)
            {
                int faults = _ai.Faults.Count;
                foreach (CommandResult r in _ai.Advance(ticks)) ResultReceived?.Invoke(r);
                if (_ai.Faults.Count > faults)
                {
                    Clock.Pause();
                    Faulted?.Invoke($"AI fault at tick {_ai.Faults[^1].Tick}, country {_ai.Faults[^1].Country.Value}, policy {_ai.Faults[^1].Policy}: {_ai.Faults[^1].Message}");
                }
            }
            else
            {
                _host.Advance(ticks);
                Publish();
            }
        }
        catch (Exception e)
        {
            Clock.Pause();
            Faulted?.Invoke("Simulation stopped: " + e.Message);
            SnapshotChanged?.Invoke(_host.SnapshotFor(Player));
            return;
        }
        if (PauseOnEvents is { } level && EventPause.FirstIn(_host.History, Player, from, _host.Tick, level) is { } hit)
        {
            Clock.Pause();
            EventPaused?.Invoke(hit);
        }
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
