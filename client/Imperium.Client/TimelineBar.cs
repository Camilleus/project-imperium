using System;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

/// <summary>
/// Full-width, bidirectional time axis under the map. Drag or click to scrub, wheel to zoom, buttons to step by month or year, jump between
/// events, play backwards or forwards and pause. It reads the history browser and owns only presentation state; the running game is never touched.
/// </summary>
public partial class TimelineBar : PanelContainer
{
    private static readonly string[] SpeedNames = { "5 d/s", "15 d/s", "2 mo/s", "6 mo/s", "2 y/s" };

    private readonly HostBridge _bridge;
    private readonly Strip _strip;
    private readonly Label _date = new() { CustomMinimumSize = new Vector2(250, 0) };
    private readonly Button _playBack = new() { Text = "◀ Play" };
    private readonly Button _playForward = new() { Text = "Play ▶" };
    private readonly Button _live = new() { Text = "Present" };
    private readonly OptionButton _speed = new();
    private readonly CheckBox _stop = new() { Text = "Stop at events" };
    private HistoryFilter _filter = new() { Limit = int.MaxValue };

    public TimelineBar(HostBridge bridge)
    {
        _bridge = bridge;
        _strip = new Strip(this);
    }

    public HistoryTimeline Model { get; } = new();

    public HistoryFilter Filter
    {
        get => _filter;
        set
        {
            _filter = value with { Skip = 0, Limit = int.MaxValue };
            _strip.QueueRedraw();
        }
    }

    public event Action<long>? CursorChanged;

    public event Action<HistoryEventView>? EventJumped;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Palette.PanelFill, BorderColor = Palette.Gold.Darkened(0.4f), BorderWidthTop = 2, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 8 });
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        AddChild(box);
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 6);
        row.AddThemeConstantOverride("v_separation", 4);
        box.AddChild(row);
        _date.AddThemeColorOverride("font_color", Palette.Gold);
        row.AddChild(_date);
        AddButton(row, "|◀", () => Move(() => Model.Start()), "Start of history");
        AddButton(row, "−1 y", () => Move(() => Model.StepYears(-1)), "Back one year");
        AddButton(row, "−1 mo", () => Move(() => Model.StepMonths(-1)), "Back one month");
        AddButton(row, "◀ Event", () => Jump(-1), "Previous event");
        _playBack.Pressed += () => TogglePlay(-1);
        row.AddChild(_playBack);
        _playForward.Pressed += () => TogglePlay(1);
        row.AddChild(_playForward);
        AddButton(row, "Event ▶", () => Jump(1), "Next event");
        AddButton(row, "+1 mo", () => Move(() => Model.StepMonths(1)), "Forward one month");
        AddButton(row, "+1 y", () => Move(() => Model.StepYears(1)), "Forward one year");
        AddButton(row, "▶|", () => Move(() => Model.End()), "Present");
        foreach (string name in SpeedNames) _speed.AddItem(name);
        _speed.Selected = Model.SpeedIndex;
        _speed.ItemSelected += index => Model.SetSpeed((int)index);
        row.AddChild(_speed);
        _stop.Toggled += on => Model.StopAtEvents = on;
        row.AddChild(_stop);
        AddButton(row, "Zoom +", () => ZoomAround(2), "Zoom the axis in");
        AddButton(row, "Zoom −", () => ZoomAround(0.5), "Zoom the axis out");
        AddButton(row, "All", () =>
        {
            Model.ResetZoom();
            _strip.QueueRedraw();
        }, "Show the whole history");
        _live.Pressed += () => Move(() => Model.End());
        row.AddChild(_live);
        box.AddChild(_strip);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Model.Playing) return;
        long[]? ticks = null;
        if (Model.StopAtEvents)
        {
            long reach = (long)(delta * Model.TicksPerSecondNow) + 3;
            HistoryFilter look = Model.Direction > 0
                ? _filter with { FromTick = Model.Cursor - 1, ToTick = Model.Cursor + reach, Limit = 64 }
                : _filter with { FromTick = Math.Max(0, Model.Cursor - reach - 1), ToTick = Model.Cursor - 2, Limit = 64 };
            ticks = Array.ConvertAll(_bridge.History.Events(_bridge.Player, look).Events.ToArray(), e => e.Tick);
        }
        if (Model.Advance(delta, ticks) != 0 || !Model.Playing) Changed();
    }

    public void SetHorizon(long horizon)
    {
        long before = Model.Cursor;
        Model.SetHorizon(horizon);
        _strip.QueueRedraw();
        if (Model.Cursor != before) Changed();
        else Refresh();
    }

    public void GoTo(long tick) => Move(() => Model.Seek(tick));

    public void JumpToEvent(HistoryEventView e)
    {
        Model.JumpTo(e);
        EventJumped?.Invoke(e);
        Changed();
    }

    private static void AddButton(Container parent, string text, Action pressed, string tip)
    {
        var button = new Button { Text = text, TooltipText = tip };
        button.Pressed += pressed;
        parent.AddChild(button);
    }

    private void Move(Action change)
    {
        Model.Pause();
        change();
        Changed();
    }

    private void ZoomAround(double factor)
    {
        Model.Zoom(factor, Model.Cursor);
        _strip.QueueRedraw();
    }

    private void TogglePlay(int direction)
    {
        if (Model.Playing && Model.Direction == direction) Model.Pause();
        else
        {
            _bridge.Clock.Pause();
            Model.Play(direction);
        }
        Refresh();
    }

    private void Jump(int direction)
    {
        Model.Pause();
        HistoryEventView? target = direction < 0 ? Previous() : Next();
        if (target is null) return;
        JumpToEvent(target);
    }

    private HistoryEventView? Next()
    {
        HistoryPage page = _bridge.History.Events(_bridge.Player, _filter with { FromTick = Model.Cursor, Limit = 1 });
        return page.Events.IsEmpty ? null : page.Events[0];
    }

    private HistoryEventView? Previous()
    {
        if (Model.Cursor < 2) return null;
        HistoryFilter upTo = _filter with { ToTick = Model.Cursor - 2 };
        int total = _bridge.History.Events(_bridge.Player, upTo with { Limit = 0 }).Total;
        if (total == 0) return null;
        HistoryPage page = _bridge.History.Events(_bridge.Player, upTo with { Skip = total - 1, Limit = 1 });
        return page.Events.IsEmpty ? null : page.Events[0];
    }

    private void Changed()
    {
        Refresh();
        CursorChanged?.Invoke(Model.Cursor);
    }

    private void Refresh()
    {
        _date.Text = (Model.ViewingPast ? "PAST  " : "Present  ") + HistoryFormat.Date(Model.Cursor);
        _date.Modulate = Model.ViewingPast ? new Color(1f, 0.85f, 0.55f) : Colors.White;
        _playBack.Text = Model.Playing && Model.Direction < 0 ? "❚❚ Pause" : "◀ Play";
        _playForward.Text = Model.Playing && Model.Direction > 0 ? "❚❚ Pause" : "Play ▶";
        _live.Disabled = !Model.ViewingPast;
        _strip.QueueRedraw();
    }

    private sealed partial class Strip : Control
    {
        private const float Height = 54f;
        private const float Side = 8f;
        private readonly TimelineBar _owner;
        private bool _dragging;

        public Strip(TimelineBar owner)
        {
            _owner = owner;
            CustomMinimumSize = new Vector2(0, Height);
            MouseFilter = MouseFilterEnum.Stop;
            ClipContents = true;
        }

        private HistoryTimeline Model => _owner.Model;

        public override void _GuiInput(InputEvent @event)
        {
            switch (@event)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                    _dragging = click.Pressed;
                    if (click.Pressed) ClickAt(click.Position.X);
                    AcceptEvent();
                    break;
                case InputEventMouseMotion motion when _dragging:
                    _owner.Move(() => Model.Seek(TickAt(motion.Position.X)));
                    AcceptEvent();
                    break;
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                    Model.Zoom(wheel.ButtonIndex == MouseButton.WheelUp ? 1.5 : 1 / 1.5, TickAt(wheel.Position.X));
                    QueueRedraw();
                    AcceptEvent();
                    break;
            }
        }

        public override void _Draw()
        {
            float width = Size.X - Side * 2;
            if (width < 10) return;
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.10f, 0.08f, 0.06f));
            DrawAxis(width);
            long span = Math.Max(1, Model.WindowTo - Model.WindowFrom);
            long bucketTicks = Math.Max(1, (long)Math.Ceiling(span / (double)width * 4));
            HistoryFilter filter = _owner._filter with { FromTick = Math.Max(0, Model.WindowFrom - bucketTicks), ToTick = Model.WindowTo };
            ImmutableArray<HistoryBucketView> buckets = _owner._bridge.History.Buckets(_owner._bridge.Player, filter, bucketTicks);
            foreach (HistoryBucketView b in buckets)
            {
                float x = XAt(b.StartTick + bucketTicks / 2);
                if (x < 0 || x > Size.X) continue;
                float h = 8f + 7f * (int)b.TopImportance + Math.Min(10f, MathF.Log2(b.Count + 1) * 2f);
                DrawLine(new Vector2(x, 30), new Vector2(x, 30 - h), Importance(b.TopImportance), 3f);
            }
            float cursor = XAt(Model.Cursor);
            Color mark = Model.ViewingPast ? new Color(1f, 0.85f, 0.45f) : Palette.Parchment;
            DrawLine(new Vector2(cursor, 2), new Vector2(cursor, Height - 2), mark, 2f);
            DrawColoredPolygon(new[] { new Vector2(cursor - 6, 2), new Vector2(cursor + 6, 2), new Vector2(cursor, 11) }, mark);
        }

        private void DrawAxis(float width)
        {
            DrawLine(new Vector2(Side, 31), new Vector2(Side + width, 31), Palette.Parchment, 1.5f);
            long span = Math.Max(1, Model.WindowTo - Model.WindowFrom);
            double ticksPerPixel = span / (double)width;
            long[] steps = { 30, 90, 180, 360, 720, 1800, 3600, 7200, 18000, 36000, 72000, 180000, 360000 };
            long step = steps[^1];
            foreach (long s in steps)
            {
                if (s / ticksPerPixel >= 70)
                {
                    step = s;
                    break;
                }
            }
            long first = (Model.WindowFrom + step - 1) / step * step;
            Font font = ThemeDB.FallbackFont;
            for (long t = first; t <= Model.WindowTo; t += step)
            {
                float x = XAt(t);
                DrawLine(new Vector2(x, 31), new Vector2(x, 38), Palette.Parchment, 1.5f);
                string label = step >= HistoryTimeline.TicksPerYear ? "Y" + HistoryTimeline.YearOfTick(t) : HistoryFormat.ShortDate(t);
                DrawString(font, new Vector2(x + 3, 51), label, HorizontalAlignment.Left, -1, 11, new Color(Palette.Parchment, 0.8f));
            }
        }

        private void ClickAt(float x)
        {
            long span = Math.Max(1, Model.WindowTo - Model.WindowFrom);
            long reach = Math.Max(1, (long)(span / Math.Max(10f, Size.X - Side * 2) * 7));
            long tick = TickAt(x);
            HistoryPage page = _owner._bridge.History.Events(_owner._bridge.Player, _owner._filter with { FromTick = Math.Max(0, tick - reach), ToTick = tick + reach, Limit = 400 });
            HistoryEventView? best = null;
            foreach (HistoryEventView e in page.Events)
            {
                if (best is null || Math.Abs(e.Tick - tick) < Math.Abs(best.Tick - tick) || (Math.Abs(e.Tick - tick) == Math.Abs(best.Tick - tick) && e.Importance > best.Importance)) best = e;
            }
            if (best is not null)
            {
                _owner.Model.Pause();
                _owner.JumpToEvent(best);
            }
            else _owner.Move(() => Model.Seek(tick));
        }

        private float XAt(long tick)
        {
            long span = Math.Max(1, Model.WindowTo - Model.WindowFrom);
            return Side + (tick - Model.WindowFrom) / (float)span * (Size.X - Side * 2);
        }

        private long TickAt(float x)
        {
            long span = Math.Max(1, Model.WindowTo - Model.WindowFrom);
            return Model.WindowFrom + (long)Math.Round((x - Side) / Math.Max(1f, Size.X - Side * 2) * span);
        }

        private static Color Importance(HistoryImportanceLevel level) => level switch
        {
            HistoryImportanceLevel.Epochal => new Color(0.95f, 0.45f, 0.30f),
            HistoryImportanceLevel.Major => Palette.Gold,
            HistoryImportanceLevel.Notable => new Color(0.60f, 0.78f, 0.55f),
            _ => new Color(0.55f, 0.62f, 0.70f),
        };
    }
}
