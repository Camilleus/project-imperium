using System;
using System.Collections.Generic;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

/// <summary>The player's economic overview and its policy levers: the wage tax, the monthly payout of the treasury to households, and the goods the treasury buys for them.</summary>
public partial class EconomyPanel : PanelContainer
{
    private readonly RichTextLabel _text = new() { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HSlider _tax = new() { MinValue = 0, MaxValue = 40, Step = 0.5, CustomMinimumSize = new Vector2(0, 26) };
    private readonly HSlider _spending = new() { MinValue = 0, MaxValue = 100, Step = 5, CustomMinimumSize = new Vector2(0, 26) };
    private readonly HSlider _purchases = new() { MinValue = 0, MaxValue = 100, Step = 5, CustomMinimumSize = new Vector2(0, 26) };
    private readonly Label _purchasesLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly GridContainer _goodGrid = new() { Columns = 3 };
    private readonly Dictionary<int, CheckBox> _goodBoxes = new();
    private readonly Label _taxLabel = new();
    private readonly Label _spendingLabel = new();
    private readonly Label _feedback = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly EconomyHistory _history = new();
    private WorldSnapshot? _snapshot;
    private int _country;
    private bool _editingTax;
    private bool _editingSpending;
    private bool _editingPurchases;

    public event Action<CountryId, int>? TaxRateRequested;

    public event Action<CountryId, int>? PublicSpendingRequested;

    public event Action<CountryId, int, int>? PurchasesRequested;

    /// <summary>Test and smoke access to the live controls; the player uses the mouse.</summary>
    internal HSlider PurchaseSlider => _purchases;

    internal IReadOnlyDictionary<int, CheckBox> GoodBoxes => _goodBoxes;

    internal string ReportText => _text.Text;

    internal void ApplyPurchases() => RequestPurchases();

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
        box.AddChild(_purchasesLabel);
        box.AddChild(_purchases);
        box.AddChild(_goodGrid);
        var applyPurchases = new Button { Text = "Set government purchases" };
        applyPurchases.Pressed += RequestPurchases;
        box.AddChild(applyPurchases);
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
        _purchases.ValueChanged += value =>
        {
            _editingPurchases = true;
            _purchasesLabel.Text = PurchasesText(value);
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

    private static string PurchasesText(double percent) => "Treasury buys the ticked goods for households with up to " + percent.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% of its balance per month";

    private void RequestPurchases()
    {
        _editingPurchases = false;
        int mask = 0;
        foreach ((int good, CheckBox box) in _goodBoxes)
        {
            if (box.ButtonPressed) mask |= 1 << (good - 1);
        }
        PurchasesRequested?.Invoke(new CountryId(_country), (int)Math.Round(_purchases.Value * 10), mask);
    }

    private void BuildGoodBoxes(CountryEconomyView view, WorldSnapshot snapshot)
    {
        if (_goodBoxes.Count > 0) return;
        foreach (GoodView good in snapshot.Goods)
        {
            if (!EconomyFormat.InMask(view.ProcurableGoodsMask, good.Id)) continue;
            var box = new CheckBox { Text = good.Name };
            _goodBoxes[good.Id.Value] = box;
            _goodGrid.AddChild(box);
            box.Toggled += _ => _editingPurchases = true;
        }
    }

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
        BuildGoodBoxes(view, _snapshot);
        if (!_editingPurchases)
        {
            _purchases.SetValueNoSignal(country.PurchaseBudgetPermille / 10.0);
            _purchasesLabel.Text = PurchasesText(country.PurchaseBudgetPermille / 10.0);
            foreach ((int good, CheckBox box) in _goodBoxes) box.SetPressedNoSignal((country.PurchaseGoodsMask >> (good - 1) & 1) != 0);
        }
        _text.Text = $"[font_size=22][color=#f7cc52]{country.Name}[/color][/font_size]\n\n" + EconomyFormat.Report(view, _snapshot.Goods, _history, country);
    }
}
