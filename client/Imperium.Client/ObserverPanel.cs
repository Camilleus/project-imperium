using System;
using System.Text;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;
using Imperium.Host;

namespace Imperium.Client;

/// <summary>
/// Spectator's view of one country: figures, the AI's recent decisions and an honest statement of how much the AI can do. It contains no control that sends a command;
/// the only input is which country to watch.
/// </summary>
public partial class ObserverPanel : PanelContainer
{
    private readonly HostBridge _bridge;
    private readonly OptionButton _country = new();
    private readonly CheckBox _pauseOnEvents = new() { Text = "Pause when something is recorded" };
    private readonly RichTextLabel _text = new() { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private WorldSnapshot? _snapshot;
    private bool _filled;

    public ObserverPanel(HostBridge bridge) => _bridge = bridge;

    internal OptionButton CountryPicker => _country;

    internal string ReportText => _text.Text;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(430, 0);
        AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Palette.PanelFill, BorderColor = Palette.Gold.Darkened(0.4f), BorderWidthLeft = 3, ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 14, ContentMarginBottom = 14 });
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(box);
        var head = new Label { Text = "Watching" };
        head.AddThemeColorOverride("font_color", Palette.Gold);
        box.AddChild(head);
        _country.ItemSelected += index => _bridge.Observe(new CountryId((int)index + 1));
        box.AddChild(_country);
        _pauseOnEvents.Toggled += on => _bridge.PauseOnEvents = on ? HistoryImportanceLevel.Minor : null;
        box.AddChild(_pauseOnEvents);
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.AddChild(_text);
        Refresh();
    }

    public void ShowSnapshot(WorldSnapshot snapshot)
    {
        _snapshot = snapshot;
        if (IsNodeReady()) Refresh();
    }

    private void Refresh()
    {
        if (_snapshot is null) return;
        if (!_filled)
        {
            foreach (CountryView c in _snapshot.Countries) _country.AddItem(c.Name);
            _filled = true;
        }
        int index = _bridge.PlayerCountry.Value - 1;
        if (_country.Selected != index) _country.Select(index);
        CountryView country = _snapshot.Countries[index];
        CountryEconomyView? view = null;
        if (_snapshot.Economy is { } economy)
        {
            foreach (CountryEconomyView c in economy.Countries)
            {
                if (c.Country == country.Id) view = c;
            }
        }
        var sb = new StringBuilder();
        sb.Append($"[font_size=22][color=#f7cc52]{country.Name}[/color][/font_size]  [color=#b9ad94]governed by AI · you cannot command it[/color]\n");
        sb.Append($"Treasury {ViewFormat.Money(country.TreasuryMilli)}   Wage tax {ViewFormat.Percent(country.TaxBasisPoints)}   Public spending {country.PublicSpendingPermille / 10.0:0.#}%\n");
        if (view is not null)
            sb.Append($"Population {ViewFormat.Population((int)view.Population)}   Employed {EconomyFormat.EmploymentRate(view)}   Needs met {EconomyFormat.Permille(view.NeedSatisfactionPermille)}   Companies {view.Companies}\n");

        sb.Append("\n[font_size=18][color=#f7cc52]What the AI decides[/color][/font_size]\n");
        sb.Append("[color=#b9ad94]Only the wage tax, by one bounded rule (AdaptiveTaxPolicyAI). Spending, purchases, war, diplomacy and everything else have no AI yet, so those stay as the world started.[/color]\n");
        int shown = 0;
        var log = _bridge.DecisionLog;
        for (int i = log.Count - 1; i >= 0 && shown < 8; i--)
        {
            if (log[i].Command is not SetTaxRate t || t.Country != country.Id) continue;
            sb.Append($"{HistoryFormat.Date(log[i].Tick)}: set tax to {ViewFormat.Percent(t.BasisPoints)}\n");
            shown++;
        }
        if (shown == 0) sb.Append("No decision yet.\n");
        if (_bridge.AiStats is { } stats)
            sb.Append($"\n[color=#b9ad94]All countries: {stats.Decisions} decisions, {stats.Submitted} commands ({stats.Accepted} accepted, {stats.Rejected} rejected), {stats.Faults} faults[/color]");
        _text.Text = sb.ToString();
    }
}
