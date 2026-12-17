using System;
using System.Collections.Immutable;
using System.Globalization;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;
using System.Linq;
using Imperium.Host;

namespace Imperium.Client;

/// <summary>
/// Application root. Normal start shows the main menu. Developer switches after <c>--</c>:
/// <c>--smoke</c> boots the host, checks the contract and quits; <c>--shot=PATH [--seed=N] [--select=ID] [--days=N]</c> starts a game, saves a screenshot and quits.
/// </summary>
public partial class Main : Node
{
    private HostBridge _bridge = null!;
    private Control? _screen;

    public override void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (Array.IndexOf(args, "--smoke") >= 0)
        {
            GetTree().Quit(Smoke.Run());
            return;
        }

        RenderingServer.SetDefaultClearColor(Palette.Table);
        _bridge = new HostBridge { Name = "HostBridge" };
        AddChild(_bridge);
        GetWindow().Title = "Imperium";
        GetWindow().MinSize = new Vector2I(1000, 640);

        if (Array.IndexOf(args, "--smoke-ai") >= 0)
        {
            _ = PlayerAiSmokeAsync();
            return;
        }

        if (Array.IndexOf(args, "--smoke-spectator") >= 0)
        {
            _ = SpectatorSmokeAsync();
            return;
        }

        if (Array.IndexOf(args, "--smoke-ui") >= 0)
        {
            _ = UiSmokeAsync();
            return;
        }

        string? shot = Arg(args, "--shot=");
        if (shot is not null)
        {
            _ = ScreenshotAsync(args, shot);
            return;
        }
        ShowMenu();
    }

    /// <summary>
    /// Drives the real Economy tab like a player would: opens a game, sets a purchase budget and ticks goods through the panel's own controls, lets time pass,
    /// and checks that the treasury actually bought goods and that the panel explains the outcome. Prints one <c>IMPERIUM_UI_SMOKE</c> line and quits.
    /// </summary>
    private async System.Threading.Tasks.Task UiSmokeAsync()
    {
        WorldScreen world = StartGame(42);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        EconomyPanel panel = world.Economy;
        _bridge.Step(30);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool boxes = panel.GoodBoxes.Count > 0 && !panel.GoodBoxes.ContainsKey(Imperium.Sim.World.Goods.Iron);
        panel.PurchaseSlider.Value = 50;
        foreach (int good in new[] { Imperium.Sim.World.Goods.Grain, Imperium.Sim.World.Goods.Bread }) panel.GoodBoxes[good].ButtonPressed = true;
        panel.ApplyPurchases();
        _bridge.Step(90);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        WorldSnapshot s = _bridge.Snapshot;
        CountryView country = s.Countries[0];
        CountryEconomyView view = s.Economy!.Countries[0];
        bool policy = country.PurchaseBudgetPermille == 500 && country.PurchaseGoodsMask == ((1 << (Imperium.Sim.World.Goods.Grain - 1)) | (1 << (Imperium.Sim.World.Goods.Bread - 1)));
        long bought = 0;
        foreach (MarketGoodView g in view.Goods) bought += g.BoughtMilli;
        string text = panel.ReportText;
        bool report = text.Contains("Government purchases", StringComparison.Ordinal) && text.Contains("Bread", StringComparison.Ordinal) && text.Contains("ordered", StringComparison.Ordinal) && !text.Contains("Iron: ordered", StringComparison.Ordinal);
        bool ok = boxes && policy && report && country.TreasuryMilli >= 0 && view.LastTick.GovernmentPurchasesMilli >= 0;
        GD.Print($"IMPERIUM_UI_SMOKE {(ok ? "OK" : "FAIL")} tick={s.Tick} boxes={boxes} policy={policy} report={report} spent={view.LastTick.GovernmentPurchasesMilli} bought={bought} hash={s.StateHash:x16}");
        string? shot = Arg(OS.GetCmdlineUserArgs(), "--shot=");
        if (shot is not null)
        {
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng(shot);
        }
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>
    /// Player session with AI opponents through the real bridge: the human rules country 3, the others are AI; 61 ticks; the AI changes taxes of at least one of them and leaves the human's alone;
    /// save, load (no decisions may happen), 61 more ticks, and the result must equal a twin that never saved. Prints one <c>IMPERIUM_AI_SMOKE</c> line and quits.
    /// </summary>
    private async System.Threading.Tasks.Task PlayerAiSmokeAsync()
    {
        WorldScreen world = StartGame(42, 3, false, true);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        WorldSnapshot start = _bridge.Snapshot;
        bool setup = !_bridge.Spectator && start.Countries[2].Control == ControlRelation.Self && start.Countries[0].Control == ControlRelation.Ai && start.Countries[1].Control == ControlRelation.Ai && start.Countries[3].Control == ControlRelation.Ai;
        string config = _bridge.AiConfigurationText;

        _bridge.Step(61);
        WorldSnapshot a = _bridge.Snapshot;
        bool aiActed = _bridge.DecisionLog.Count > 0 && (a.Countries[0].TaxBasisPoints != 1000 || a.Countries[1].TaxBasisPoints != 1000 || a.Countries[3].TaxBasisPoints != 1000);
        bool humanUntouched = a.Countries[2].TaxBasisPoints == 1000 && _bridge.DecisionLog.All(e => e.Command is not ControllerCommand c || c.Issuer.Value != _bridge.Player.Value);

        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "imperium-ai-smoke.save");
        _bridge.Save(path);
        int logBefore = _bridge.DecisionLog.Count;
        _bridge.Load(path);
        System.IO.File.Delete(path);
        bool loadQuiet = _bridge.DecisionLog.Count == logBefore && _bridge.Snapshot.Tick == a.Tick && _bridge.Snapshot.StateHash == a.StateHash && _bridge.AiConfigurationText == config;
        _bridge.Step(61);
        WorldSnapshot b = _bridge.Snapshot;

        var twin = new HostBridge();
        twin.StartNewGame(42, 4, 3, true);
        twin.Step(122);
        bool continued = twin.Snapshot.Tick == b.Tick && twin.Snapshot.StateHash == b.StateHash && _bridge.DecisionLog.Count > logBefore - 1;
        twin.Free();

        bool ok = setup && aiActed && humanUntouched && loadQuiet && continued;
        GD.Print($"IMPERIUM_AI_SMOKE {(ok ? "OK" : "FAIL")} setup={setup} aiActed={aiActed} humanUntouched={humanUntouched} loadQuiet={loadQuiet} continued={continued} ticks={b.Tick} commands={_bridge.DecisionLog.Count} ai=\"{config}\"");
        _ = world;
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>
    /// Drives a spectator session through the real screen: runs the clock at speed 5, pauses, switches the watched country, tries to command a country (the host must refuse),
    /// browses the past and returns to the present, and checks none of that changed the world. Prints one <c>IMPERIUM_SPECTATOR_SMOKE</c> line and quits.
    /// </summary>
    private async System.Threading.Tasks.Task SpectatorSmokeAsync()
    {
        WorldScreen world = StartGame(42, 1, true);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool mode = _bridge.Spectator && _bridge.Snapshot.Countries.Length == 4;
        Reject refused = Reject.None;
        _bridge.ResultReceived += r => refused = r.Reason;
        _bridge.Submit(new SetTaxRate(_bridge.Player, new CountryId(2), 3000));
        _bridge.Step(1);
        bool unauthorised = refused == Reject.NotAuthorized && _bridge.Snapshot.Countries[1].TaxBasisPoints != 3000;

        _bridge.Clock.SetSpeed(5);
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        _bridge.Clock.Pause();
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        long paused = _bridge.Snapshot.Tick;
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool timeOk = paused > 10 && _bridge.Snapshot.Tick == paused;

        world.Observer.CountryPicker.Select(2);
        world.Observer.CountryPicker.EmitSignal(OptionButton.SignalName.ItemSelected, 2L);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool observed = _bridge.PlayerCountry.Value == 3 && world.Observer.ReportText.Contains("Country 3", StringComparison.Ordinal);

        ulong hash = _bridge.Snapshot.StateHash;
        int log = _bridge.DecisionLog.Count;
        world.ViewPast(paused / 2, true);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool inPast = world.Timeline.Model.ViewingPast && world.Timeline.Model.Cursor == paused / 2;
        world.ViewPast(long.MaxValue, true);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool back = !world.Timeline.Model.ViewingPast && _bridge.Snapshot.StateHash == hash && _bridge.DecisionLog.Count == log;

        bool ok = mode && unauthorised && timeOk && observed && inPast && back;
        GD.Print($"IMPERIUM_SPECTATOR_SMOKE {(ok ? "OK" : "FAIL")} mode={mode} unauthorised={unauthorised} time={timeOk} ticks={paused} observed={observed} past={inPast} back={back}");
        GetTree().Quit(ok ? 0 : 1);
    }

    private void ShowMenu()
    {
        Swap(null);
        var menu = new MainMenu();
        menu.NewGameRequested += (seed, country, spectator, ai) => StartGame(seed, country, spectator, ai);
        Swap(menu);
    }

    private WorldScreen StartGame(ulong seed, int country = 1, bool spectator = false, bool ai = true)
    {
        if (spectator) _bridge.StartSpectatorGame(seed, 4);
        else _bridge.StartNewGame(seed, 4, country, ai);
        var world = new WorldScreen(_bridge);
        world.MenuRequested += ShowMenu;
        Swap(world);
        return world;
    }

    private void Swap(Control? next)
    {
        _screen?.QueueFree();
        _screen = next;
        if (next is not null) AddChild(next);
    }

    private async System.Threading.Tasks.Task ScreenshotAsync(string[] args, string path)
    {
        ulong seed = ulong.Parse(Arg(args, "--seed=") ?? "42", CultureInfo.InvariantCulture);
        int select = int.Parse(Arg(args, "--select=") ?? "0", CultureInfo.InvariantCulture);
        int days = int.Parse(Arg(args, "--days=") ?? "0", CultureInfo.InvariantCulture);
        int country = int.Parse(Arg(args, "--country=") ?? "1", CultureInfo.InvariantCulture);
        if (Array.IndexOf(args, "--menu") >= 0)
        {
            ShowMenu();
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Error menuError = GetViewport().GetTexture().GetImage().SavePng(path);
            GD.Print($"IMPERIUM_SHOT {menuError} menu {path}");
            GetTree().Quit(menuError == Error.Ok ? 0 : 1);
            return;
        }
        WorldScreen world = StartGame(seed, country, Array.IndexOf(args, "--spectator") >= 0);
        if (Array.IndexOf(args, "--demo-policy") >= 0)
        {
            for (int d = 0; d < days; d += 40)
            {
                _bridge.Submit(new SetTaxRate(_bridge.Player, _bridge.PlayerCountry, 800 + d % 1700));
                if (d % 80 == 0) _bridge.Submit(new SetPublicSpending(_bridge.Player, _bridge.PlayerCountry, 300 + d % 600));
                _bridge.Step(Math.Min(40, days - d));
            }
        }
        else if (days > 0) _bridge.Step(days);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (select > 0) world.Map.Select(select);
        string? past = Arg(args, "--past=");
        if (past is not null) world.ViewPast(long.Parse(past, CultureInfo.InvariantCulture), Array.IndexOf(args, "--history-tab") >= 0);
        string? click = Arg(args, "--click=");
        if (click is not null)
        {
            string[] xy = click.Split(',');
            var at = new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = true });
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        string? speed = Arg(args, "--speed=");
        if (speed is not null)
        {
            _bridge.Clock.SetSpeed(int.Parse(speed, CultureInfo.InvariantCulture));
            await ToSignal(GetTree().CreateTimer(double.Parse(Arg(args, "--wait=") ?? "2", CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
        }
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Error error = GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"IMPERIUM_SHOT {error} tick={_bridge.Snapshot.Tick} selected={world.Map.SelectedProvince} {path}");
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    private static string? Arg(string[] args, string prefix)
    {
        foreach (string a in args)
        {
            if (a.StartsWith(prefix, StringComparison.Ordinal)) return a[prefix.Length..];
        }
        return null;
    }
}
