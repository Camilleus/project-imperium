using System;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

/// <summary>The player's economic overview and its two policy levers: the wage tax and the monthly payout of the treasury to households.</summary>
public partial class EconomyPanel : PanelContainer
{
    private readonly RichTextLabel _text = new() { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HSlider _tax = new() { MinValue = 0, MaxValue = 40, Step = 0.5, CustomMinimumSize = new Vector2(0, 26) };
    private readonly HSlider _spending = new() { MinValue = 0, MaxValue = 100, Step = 5, CustomMinimumSize = new Vector2(0, 26) };
    private readonly Label _taxLabel = new();
    private readonly Label _spendingLabel = new();
    private readonly Label _feedback = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly EconomyHistory _history = new();
    private WorldSnapshot? _snapshot;
    private int _country;
    private bool _editingTax;
    private bool _editingSpending;

    public event Action<CountryId, int>? TaxRateRequested;

    public event Action<CountryId, int>? PublicSpendingRequested;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(340, 0);
        AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Palette.PanelFill, BorderColor = Palette.Gold.Darkened(0.4f), BorderWidthLeft = 3, ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 14, ContentMarginBottom = 14 });
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(box);

        box.AddChild(Heading("Policy"));
        box.AddChild(_taxLabel);
        box.AddChild(_tax);
        var applyTax = new Button { Text = "Set wage tax" };
        applyTax.Pressed += () =>
        {
            _editingTax = false;
            TaxRateRequested?.Invoke(new CountryId(_country), (int)Math.Round(_tax.Value * 100));
        };
        box.AddChild(applyTax);
        box.AddChild(_spendingLabel);
        box.AddChild(_spending);
        var applySpending = new Button { Text = "Set public spending" };
        applySpending.Pressed += () =>
        {
            _editingSpending = false;
            PublicSpendingRequested?.Invoke(new CountryId(_country), (int)Math.Round(_spending.Value * 10));
        };
        box.AddChild(applySpending);
        box.AddChild(_feedback);
        _tax.ValueChanged += value =>
        {
            _editingTax = true;
            _taxLabel.Text = TaxText(value);
        };
        _spending.ValueChanged += value =>
        {
            _editingSpending = true;
            _spendingLabel.Text = SpendingText(value);
        };
        box.AddChild(new HSeparator());
        box.AddChild(_text);
        Refresh();
    }

    public void ShowSnapshot(WorldSnapshot snapshot)
    {
        _snapshot = snapshot;
        _history.Observe(snapshot);
        Refresh();
    }

    public void ShowResult(CommandResult result) =>
        _feedback.Text = result.Accepted ? "Policy changed." : "Rejected: " + ViewFormat.Describe(result.Reason) + ".";

    private static Label Heading(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", Palette.Gold);
        return label;
    }

    private static string TaxText(double percent) => "Wage tax " + percent.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "% of every wage paid";

    private static string SpendingText(double percent) => "Treasury pays out " + percent.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% of its balance per month, to households by population";

    private void Refresh()
    {
        if (!IsNodeReady()) return;
        CountryEconomyView? view = _snapshot?.Economy is { } economy && economy.Countries.Length > 0 ? economy.Countries[0] : null;
        if (_snapshot is null || view is null)
        {
            _text.Text = "No economy to show.";
            return;
        }
        CountryView country = _snapshot.Countries[view.Country.Value - 1];
        _country = country.Id.Value;
        if (!_editingTax)
        {
            _tax.SetValueNoSignal(country.TaxBasisPoints / 100.0);
            _taxLabel.Text = TaxText(country.TaxBasisPoints / 100.0);
        }
        if (!_editingSpending)
        {
            _spending.SetValueNoSignal(country.PublicSpendingPermille / 10.0);
            _spendingLabel.Text = SpendingText(country.PublicSpendingPermille / 10.0);
        }
        _text.Text = $"[font_size=22][color=#f7cc52]{country.Name}[/color][/font_size]\n\n" + EconomyFormat.Report(view, _snapshot.Goods, _history);
    }
}
