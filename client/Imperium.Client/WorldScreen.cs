using System;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

public partial class WorldScreen : Control
{
    private readonly HostBridge _bridge;
    private readonly MapCanvas _map = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly InspectPanel _inspect = new();
    private readonly EconomyPanel _economy = new();
    private readonly ObserverPanel _observer;
    private readonly HistoryPanel _history;
    private readonly TimelineBar _timeline;
    private readonly TabContainer _tabs = new() { CustomMinimumSize = new Vector2(430, 0) };
    private readonly Label _date = new();
    private readonly Label _stats = new();
    private readonly Label _note = new() { Modulate = Palette.Gold };
    private readonly Button _pause = new() { Text = "Play", ToggleMode = false, CustomMinimumSize = new Vector2(70, 0) };
    private readonly Button[] _speed = new Button[SimClock.MaxSpeed];

    public event Action? MenuRequested;

    public WorldScreen(HostBridge bridge)
    {
        _bridge = bridge;
        _history = new HistoryPanel(bridge);
        _observer = new ObserverPanel(bridge);
        _timeline = new TimelineBar(bridge);
    }

    public MapCanvas Map => _map;

    internal EconomyPanel Economy => _economy;

    internal ObserverPanel Observer => _observer;

    internal TimelineBar Timeline => _timeline;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 0);
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Palette.PanelFill, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 8, ContentMarginBottom = 8 });
        root.AddChild(bar);
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 8);
        row.AddThemeConstantOverride("v_separation", 4);
        bar.AddChild(row);
        if (_bridge.Spectator)
        {
            var badge = new Label { Text = "SPECTATOR" };
            badge.AddThemeColorOverride("font_color", new Color(0.55f, 0.85f, 0.9f));
            badge.AddThemeFontSizeOverride("font_size", 14);
            row.AddChild(badge);
        }
        _date.AddThemeFontSizeOverride("font_size", 18);
        _date.AddThemeColorOverride("font_color", Palette.Gold);
        _date.CustomMinimumSize = new Vector2(230, 0);
        row.AddChild(_date);
        _pause.Pressed += () => SetPaused(!_bridge.Clock.Paused);
        row.AddChild(_pause);
        for (int i = 0; i < _speed.Length; i++)
        {
            int speed = i + 1;
            _speed[i] = new Button { Text = new[] { "1", "2", "3", "4", "5" }[i], TooltipText = new[] { "1 day per second", "2 days per second", "5 days per second", "15 days per second", "60 days per second" }[i], CustomMinimumSize = new Vector2(36, 0) };
            _speed[i].Pressed += () => SetSpeed(speed);
            row.AddChild(_speed[i]);
        }
        AddAdvanceButtons(row);
        row.AddChild(_stats);
        row.AddChild(_note);
        var save = new Button { Text = "Save" };
        save.Pressed += SaveGame;
        row.AddChild(save);
        var load = new Button { Text = "Load" };
        load.Pressed += LoadGame;
        row.AddChild(load);
        var menu = new Button { Text = "Menu" };
        menu.Pressed += () => MenuRequested?.Invoke();
        row.AddChild(menu);

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 0);
        root.AddChild(body);
        body.AddChild(_map);
        _inspect.Name = "Province";
        _economy.Name = "Economy";
        if (_bridge.Spectator)
        {
            _observer.Name = "Observe";
            _tabs.AddChild(_observer);
        }
        else _tabs.AddChild(_economy);
        _history.Name = "History";
        _tabs.AddChild(_history);
        _tabs.AddChild(_inspect);
        body.AddChild(_tabs);
        root.AddChild(_timeline);

        _map.ProvinceSelected += _inspect.ShowProvince;
        _map.ProvinceSelected += _history.ShowProvince;
        _history.EventChosen += _timeline.JumpToEvent;
        _history.FilterChanged += filter => _timeline.Filter = filter;
        _timeline.CursorChanged += ShowPast;
        _timeline.EventJumped += e =>
        {
            _map.Highlight(System.Linq.Enumerable.Select(e.Provinces, p => p.Value));
            _history.Select(e.Id);
        };
        _economy.TaxRateRequested += (country, basisPoints) => _bridge.Submit(new SetTaxRate(_bridge.Player, country, basisPoints));
        _economy.PublicSpendingRequested += (country, permille) => _bridge.Submit(new SetPublicSpending(_bridge.Player, country, permille));
        _economy.PurchasesRequested += (country, budget, mask) => _bridge.Submit(new SetGovernmentPurchases(_bridge.Player, country, budget, mask));
        _bridge.SnapshotChanged += OnSnapshot;
        _bridge.ResultReceived += _economy.ShowResult;
        _bridge.Faulted += message => _note.Text = message;
        _bridge.EventPaused += e =>
        {
            _note.Text = "Paused: " + HistoryFormat.Short(e, id => _bridge.Snapshot.Countries[id.Value - 1].Name);
            UpdateButtons();
        };
        OnSnapshot(_bridge.Snapshot);
        UpdateButtons();
    }

    /// <summary>Advance the paused world by a fixed span; the same ticks a running clock would have produced.</summary>
    private void AddAdvanceButtons(Container row)
    {
        foreach ((string text, int ticks) in new[] { ("+1 d", 1), ("+1 m", 30), ("+1 y", 360) })
        {
            var button = new Button { Text = text, TooltipText = "Advance the world by one " + (ticks == 1 ? "day" : ticks == 30 ? "month" : "year") };
            button.Pressed += () =>
            {
                _bridge.Clock.Pause();
                _timeline.GoTo(long.MaxValue);
                _bridge.Step(ticks);
                UpdateButtons();
            };
            row.AddChild(button);
        }
    }

    public override void _ExitTree()
    {
        _bridge.SnapshotChanged -= OnSnapshot;
        _bridge.ResultReceived -= _economy.ShowResult;
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Space: SetPaused(!_bridge.Clock.Paused); break;
            case Key.Key1: SetSpeed(1); break;
            case Key.Key2: SetSpeed(2); break;
            case Key.Key3: SetSpeed(3); break;
            case Key.Key4: SetSpeed(4); break;
            case Key.Key5: SetSpeed(5); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private static string SavePath => ProjectSettings.GlobalizePath("user://imperium.save");

    private void SaveGame()
    {
        _bridge.Clock.Pause();
        UpdateButtons();
        try
        {
            _bridge.Save(SavePath);
            _note.Text = "Game saved.";
        }
        catch (Exception e) when (e is Imperium.Host.SaveException or System.IO.IOException or UnauthorizedAccessException)
        {
            _note.Text = "Could not save: " + e.Message;
        }
    }

    private void LoadGame()
    {
        try
        {
            _bridge.Load(SavePath);
            UpdateButtons();
            _note.Text = "Game loaded.";
        }
        catch (Exception e) when (e is Imperium.Host.SaveException or System.IO.IOException or UnauthorizedAccessException)
        {
            _note.Text = "Could not load: " + e.Message;
        }
    }

    private void SetPaused(bool paused)
    {
        if (!paused && _timeline.Model.ViewingPast) _timeline.GoTo(long.MaxValue);
        if (paused) _bridge.Clock.Pause();
        else _bridge.Clock.Resume();
        UpdateButtons();
    }

    private void SetSpeed(int speed)
    {
        _bridge.Clock.SetSpeed(speed);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _pause.Text = _bridge.Clock.Paused ? "Play" : "Pause";
        for (int i = 0; i < _speed.Length; i++) _speed[i].Disabled = !_bridge.Clock.Paused && _bridge.Clock.Speed == i + 1;
    }

    public void ViewPast(long tick, bool showHistoryTab)
    {
        _timeline.GoTo(tick);
        if (showHistoryTab) _tabs.CurrentTab = _history.GetIndex();
    }

    /// <summary>Browsing the past: the game is paused and the map shows the political state at the chosen tick. Returning to the present restores the live map.</summary>
    private void ShowPast(long tick)
    {
        if (_timeline.Model.ViewingPast)
        {
            _bridge.Clock.Pause();
            UpdateButtons();
            _map.ShowHistory(_bridge.History.PoliticalMapAt(_bridge.Player, tick));
        }
        else
        {
            _map.ShowHistory(null);
            _map.Highlight(Array.Empty<int>());
        }
    }

    private void OnSnapshot(WorldSnapshot snapshot)
    {
        _date.Text = ViewFormat.Date(snapshot);
        CountryView mine = snapshot.Countries[_bridge.PlayerCountry.Value - 1];
        CountryEconomyView? economy = null;
        if (snapshot.Economy is { } ev)
        {
            foreach (CountryEconomyView c in ev.Countries)
            {
                if (c.Country == mine.Id) economy = c;
            }
        }
        _stats.Text = economy is null
            ? mine.Name
            : $"{mine.Name}   Treasury {ViewFormat.Money(mine.TreasuryMilli)}   Population {ViewFormat.Population((int)economy.Population)}   Employed {EconomyFormat.EmploymentRate(economy)}   Needs met {EconomyFormat.Permille(economy.NeedSatisfactionPermille)}";
        _map.ShowWorld(snapshot);
        _history.ShowSnapshot(snapshot);
        _timeline.SetHorizon(snapshot.Tick);
        _inspect.ShowSnapshot(snapshot);
        _economy.ShowSnapshot(snapshot);
        _observer.ShowSnapshot(snapshot);
    }
}
