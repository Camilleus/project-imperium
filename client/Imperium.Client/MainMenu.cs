using System;
using System.Globalization;
using Godot;

namespace Imperium.Client;

public partial class MainMenu : Control
{
    private LineEdit _seed = null!;
    private Label _error = null!;

    private OptionButton _country = null!;

    private OptionButton _mode = null!;
    private CheckBox _ai = null!;

    /// <summary>Seed, country to rule (ignored when spectating), whether to spectate, whether the AI governs the other countries (ignored when spectating).</summary>
    public event Action<ulong, int, bool, bool>? NewGameRequested;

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
        box.AddChild(Styled(new Label { Text = "Mode" }, 14, Palette.Parchment));
        _mode = new OptionButton { CustomMinimumSize = new Vector2(0, 36) };
        _mode.AddItem("Play a country");
        _mode.AddItem("Spectate: the AI governs every country");
        _mode.ItemSelected += index => _country.Disabled = index == 1;
        box.AddChild(_mode);
        box.AddChild(Styled(new Label { Text = "Country to rule" }, 14, Palette.Parchment));
        _country = new OptionButton { CustomMinimumSize = new Vector2(0, 36) };
        for (int i = 1; i <= 4; i++) _country.AddItem("Country " + i);
        box.AddChild(_country);
        _ai = new CheckBox { Text = "AI governs the other countries", ButtonPressed = true };
        box.AddChild(_ai);
        box.AddChild(Styled(new Label { Text = "The AI only sets the wage tax; it has no other decisions yet. Switch it off and the other countries keep their starting policy." }, 12, new Color(Palette.Parchment, 0.7f)));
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
        NewGameRequested?.Invoke(seed, _country.Selected + 1, _mode.Selected == 1, _ai.ButtonPressed);
    }

    private static Label Styled(Label label, int size, Color color)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
