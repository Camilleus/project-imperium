using System;
using System.Globalization;
using Godot;

namespace Imperium.Client;

public partial class MainMenu : Control
{
    private LineEdit _seed = null!;
    private Label _error = null!;

    private OptionButton _country = null!;

    public event Action<ulong, int>? NewGameRequested;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var backdrop = new ColorRect { Color = Palette.Table };
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var center = new CenterContainer();
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(360, 0) };
        box.AddThemeConstantOverride("separation", 12);
        center.AddChild(box);

        box.AddChild(Styled(new Label { Text = "IMPERIUM", HorizontalAlignment = HorizontalAlignment.Center }, 56, Palette.Gold));
        box.AddChild(Styled(new Label { Text = "A living world, one day at a time", HorizontalAlignment = HorizontalAlignment.Center }, 16, Palette.Parchment));
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 24) });

        box.AddChild(Styled(new Label { Text = "World seed" }, 14, Palette.Parchment));
        _seed = new LineEdit { Text = "42", PlaceholderText = "any whole number", CustomMinimumSize = new Vector2(0, 36) };
        _seed.TextSubmitted += _ => StartGame();
        box.AddChild(_seed);
        box.AddChild(Styled(new Label { Text = "Country to rule" }, 14, Palette.Parchment));
        _country = new OptionButton { CustomMinimumSize = new Vector2(0, 36) };
        for (int i = 1; i <= 4; i++) _country.AddItem("Country " + i);
        box.AddChild(_country);
        box.AddChild(Styled(new Label { Text = "The other three countries are governed by AI." }, 12, new Color(Palette.Parchment, 0.7f)));
        _error = Styled(new Label(), 13, new Color(0.9f, 0.45f, 0.4f));
        box.AddChild(_error);

        var newGame = new Button { Text = "New Game", CustomMinimumSize = new Vector2(0, 44) };
        newGame.Pressed += StartGame;
        box.AddChild(newGame);
        var quit = new Button { Text = "Quit", CustomMinimumSize = new Vector2(0, 36) };
        quit.Pressed += () => GetTree().Quit();
        box.AddChild(quit);
        _seed.GrabFocus();
    }

    private void StartGame()
    {
        if (!ulong.TryParse(_seed.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong seed))
        {
            _error.Text = "The seed must be a whole number, 0 or more.";
            return;
        }
        NewGameRequested?.Invoke(seed, _country.Selected + 1);
    }

    private static Label Styled(Label label, int size, Color color)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
