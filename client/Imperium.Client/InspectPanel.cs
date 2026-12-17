using System;
using System.Text;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

/// <summary>Read-only inspection of the selected province and its owner.</summary>
public partial class InspectPanel : PanelContainer
{
    private readonly RichTextLabel _text = new() { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsVertical = SizeFlags.ExpandFill };
    private WorldSnapshot? _snapshot;
    private int _province;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(340, 0);
        var style = new StyleBoxFlat { BgColor = Palette.PanelFill, BorderColor = Palette.Gold.Darkened(0.4f), BorderWidthLeft = 3, ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 14, ContentMarginBottom = 14 };
        AddThemeStyleboxOverride("panel", style);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(box);
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.AddChild(_text);

        Refresh();
    }

    public void ShowProvince(int province)
    {
        _province = province;
        Refresh();
    }

    public void ShowSnapshot(WorldSnapshot snapshot)
    {
        _snapshot = snapshot;
        Refresh();
    }

    private void Refresh()
    {
        if (!IsNodeReady()) return;
        if (_snapshot is null || _province == 0)
        {
            _text.Text = "[font_size=22][color=#f7cc52]Nothing selected[/color][/font_size]\n\nClick a province on the map to inspect it.\n\n[color=#b9ad94]Space pauses, 1 / 2 / 3 change the speed.[/color]";
            return;
        }

        ProvinceView p = _snapshot.Provinces[_province - 1];
        CountryView owner = _snapshot.Countries[p.Owner.Value - 1];
        Color ownerColor = Palette.Country(owner.Id.Value);
        var sb = new StringBuilder();
        sb.Append($"[font_size=24][color=#f7cc52]{p.Name}[/color][/font_size]\n");
        sb.Append($"[color=#{ownerColor.ToHtml(false)}]■[/color] {owner.Name}{(owner.Control switch { ControlRelation.Self => " (you)", ControlRelation.Ai => " (AI)", ControlRelation.Human => " (player)", _ => " (uncontrolled)" })}\n\n");
        sb.Append($"Terrain: {ViewFormat.Title(p.Terrain)}\n");
        sb.Append($"Coast: {(p.Coastal ? "yes" : "no")}    River: {(p.HasRiver ? "yes" : "no")}\n");
        sb.Append($"Area: {p.CellCount} cells\n");
        sb.Append($"Population: {ViewFormat.Population(p.Population)}\n\n");

        sb.Append("[color=#f7cc52]Settlements[/color]\n");
        if (p.Settlements.IsEmpty) sb.Append("  none\n");
        foreach (SettlementId id in p.Settlements)
        {
            SettlementView st = _snapshot.Settlements[id.Value - 1];
            sb.Append($"  {st.Name}, {st.Kind} — {ViewFormat.Population(st.Population)}\n");
        }

        sb.Append("\n[color=#f7cc52]Resources[/color]\n");
        foreach (DepositView d in p.Deposits) sb.Append($"  {_snapshot.Goods[d.Good.Value - 1].Name}  {ViewFormat.Richness(d.Richness)}\n");

        sb.Append("\n[color=#f7cc52]Borders[/color]\n  ");
        for (int i = 0; i < p.Neighbours.Length; i++)
        {
            ProvinceView n = _snapshot.Provinces[p.Neighbours[i].Value - 1];
            sb.Append(i > 0 ? ", " : string.Empty).Append(n.Name);
        }

        sb.Append("\n\n[color=#f7cc52]Country[/color]\n");
        sb.Append($"  Treasury: {ViewFormat.Money(owner.TreasuryMilli)}\n");
        sb.Append($"  Wage tax: {ViewFormat.Percent(owner.TaxBasisPoints)}\n");
        _text.Text = sb.ToString();
    }
}
