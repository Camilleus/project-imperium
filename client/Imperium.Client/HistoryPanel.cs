using System;
using System.Collections.Immutable;
using System.Text;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

/// <summary>
/// The chronicle: a filterable list of recorded events (world, one country, one province), the selected event's facts, and the holdings history
/// of the selected province. Selecting an event asks the timeline to jump to its date. Every line is formatted from recorded data.
/// </summary>
public partial class HistoryPanel : PanelContainer
{
    private const int PageSize = 100;

    private readonly HostBridge _bridge;
    private readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 220) };
    private readonly RichTextLabel _detail = new() { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(0, 150) };
    private readonly Label _summary = new();
    private readonly CheckBox[] _categories = new CheckBox[3];
    private readonly OptionButton _importance = new();
    private readonly OptionButton _scope = new();
    private readonly Button _prev = new() { Text = "◀" };
    private readonly Button _next = new() { Text = "▶" };
    private ImmutableArray<HistoryEventView> _shown = ImmutableArray<HistoryEventView>.Empty;
    private int _page;
    private int _province;
    private WorldSnapshot? _snapshot;

    public HistoryPanel(HostBridge bridge) => _bridge = bridge;

    public event Action<HistoryEventView>? EventChosen;

    public event Action<HistoryFilter>? FilterChanged;

    public HistoryFilter Filter { get; private set; } = new();

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(430, 0);
        AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Palette.PanelFill, BorderColor = Palette.Gold.Darkened(0.4f), BorderWidthLeft = 3, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 12, ContentMarginBottom = 12 });
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        AddChild(box);
        _summary.AddThemeColorOverride("font_color", Palette.Gold);
        box.AddChild(_summary);

        var scope = new HBoxContainer();
        box.AddChild(scope);
        scope.AddChild(new Label { Text = "Show" });
        foreach (string s in new[] { "World", "My country", "Selected province" }) _scope.AddItem(s);
        _scope.ItemSelected += _ => Apply();
        scope.AddChild(_scope);
        var level = new HBoxContainer();
        box.AddChild(level);
        level.AddChild(new Label { Text = "Importance" });
        foreach (string s in new[] { "All", "Notable +", "Major +" }) _importance.AddItem(s);
        _importance.ItemSelected += _ => Apply();
        level.AddChild(_importance);
        var cats = new HBoxContainer();
        box.AddChild(cats);
        string[] names = { "Founding", "Policy", "Territory" };
        for (int i = 0; i < 3; i++)
        {
            _categories[i] = new CheckBox { Text = names[i], ButtonPressed = true };
            _categories[i].Toggled += _ => Apply();
            cats.AddChild(_categories[i]);
        }

        box.AddChild(_list);
        _list.ItemSelected += OnSelected;
        var paging = new HBoxContainer();
        box.AddChild(paging);
        _prev.Pressed += () => Page(-1);
        _next.Pressed += () => Page(1);
        paging.AddChild(_prev);
        paging.AddChild(_next);
        box.AddChild(_detail);
        Apply();
    }

    public void ShowSnapshot(WorldSnapshot snapshot)
    {
        _snapshot = snapshot;
        if (IsNodeReady()) Reload();
    }

    public void ShowProvince(int province)
    {
        _province = province;
        if (IsNodeReady() && _scope.Selected == 2) Apply();
    }

    public void Select(long eventId)
    {
        for (int i = 0; i < _shown.Length; i++)
        {
            if (_shown[i].Id == eventId)
            {
                _list.Select(i);
                ShowDetail(_shown[i]);
                return;
            }
        }
    }

    private void Apply()
    {
        _page = 0;
        HistoryCategories categories = HistoryCategories.None;
        if (_categories[0].ButtonPressed) categories |= HistoryCategories.Country;
        if (_categories[1].ButtonPressed) categories |= HistoryCategories.Policy;
        if (_categories[2].ButtonPressed) categories |= HistoryCategories.Territory;
        Filter = new HistoryFilter
        {
            Categories = categories,
            MinImportance = (HistoryImportanceLevel)_importance.Selected,
            Country = _scope.Selected == 1 ? _bridge.PlayerCountry : default,
            Province = _scope.Selected == 2 ? new ProvinceId(_province) : default,
        };
        FilterChanged?.Invoke(Filter);
        Reload();
    }

    private void Page(int delta)
    {
        _page = Math.Max(0, _page + delta);
        Reload();
    }

    private void Reload()
    {
        if (!_bridge.Running) return;
        HistoryPage page = _bridge.History.Events(_bridge.Player, Filter with { Skip = _page * PageSize, Limit = PageSize });
        _shown = page.Events;
        _list.Clear();
        foreach (HistoryEventView e in _shown) _list.AddItem($"{HistoryFormat.Date(e)}  {HistoryFormat.Short(e, CountryName)}");
        int first = page.Total == 0 ? 0 : _page * PageSize + 1;
        _summary.Text = _scope.Selected == 2 && _province == 0
            ? "Select a province on the map"
            : $"{page.Total} event(s)  ·  showing {first}–{_page * PageSize + _shown.Length}";
        _prev.Disabled = _page == 0;
        _next.Disabled = (_page + 1) * PageSize >= page.Total;
        if (_scope.Selected == 2 && _province != 0) _detail.Text = ProvinceText();
        else if (_shown.IsEmpty) _detail.Text = "[color=#b9ad94]No recorded events match these filters.\nOnly policy changes and foundations exist so far; wars, rulers and border changes are not simulated yet.[/color]";
    }

    private void OnSelected(long index)
    {
        if (index < 0 || index >= _shown.Length) return;
        HistoryEventView e = _shown[(int)index];
        ShowDetail(e);
        EventChosen?.Invoke(e);
    }

    private void ShowDetail(HistoryEventView e)
    {
        var sb = new StringBuilder();
        sb.Append($"[font_size=18][color=#f7cc52]{HistoryFormat.Kind(e.Kind)}[/color][/font_size]  [color=#b9ad94]#{e.Id} · {HistoryFormat.Date(e)} · {e.Importance}[/color]\n");
        sb.Append(HistoryFormat.Line(e, CountryName)).Append('\n');
        foreach (HistoryFieldView f in e.Data) sb.Append($"[color=#b9ad94]{f.Key}[/color] {f.Value}   ");
        if (!e.Secondary.IsEmpty) sb.Append("\nAlso concerns: ").Append(string.Join(", ", System.Linq.Enumerable.Select(e.Secondary, CountryName)));
        if (e.CauseEventId != 0) sb.Append($"\nCaused by event #{e.CauseEventId}");
        if (_province != 0 && _scope.Selected == 2) sb.Append("\n\n").Append(ProvinceText());
        _detail.Text = sb.ToString();
    }

    private string ProvinceText()
    {
        ProvinceHistoryView history = _bridge.History.ProvinceHistory(_bridge.Player, new ProvinceId(_province));
        var sb = new StringBuilder();
        sb.Append($"[font_size=18][color=#f7cc52]Province {_province}[/color][/font_size]\nFounding holder: {CountryName(history.Genesis.Owner)}\n");
        if (history.Changes.IsEmpty) sb.Append("[color=#b9ad94]Its holder has never changed.[/color]");
        foreach (ProvinceChangeView c in history.Changes)
        {
            string text = c.After.Owner != c.Before.Owner ? $"owner {CountryName(c.Before.Owner)} → {CountryName(c.After.Owner)}"
                : c.After.Controller != c.Before.Controller ? $"controlled by {CountryName(c.After.Controller)}"
                : c.After.Integrated != c.Before.Integrated ? "administratively integrated" : "no change";
            sb.Append($"Y{c.Year} M{c.Month:D2} D{c.Day:D2}  {HistoryFormat.Kind(c.Kind)}: {text}\n");
        }
        return sb.ToString();
    }

    private string CountryName(CountryId id) => _snapshot is not null && id.Value >= 1 && id.Value <= _snapshot.Countries.Length ? _snapshot.Countries[id.Value - 1].Name : "Country " + id.Value;
}
