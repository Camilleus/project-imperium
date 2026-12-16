using System;
using System.Collections.Immutable;
using System.Globalization;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;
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

        string? shot = Arg(args, "--shot=");
        if (shot is not null)
        {
            _ = ScreenshotAsync(args, shot);
            return;
        }
        ShowMenu();
    }

    private void ShowMenu()
    {
        Swap(null);
        var menu = new MainMenu();
        menu.NewGameRequested += (seed, country) => StartGame(seed, country);
        Swap(menu);
    }

    private WorldScreen StartGame(ulong seed, int country = 1)
    {
        _bridge.StartNewGame(seed, 4, country);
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
        WorldScreen world = StartGame(seed, country);
        if (days > 0) _bridge.Step(days);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (select > 0) world.Map.Select(select);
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
