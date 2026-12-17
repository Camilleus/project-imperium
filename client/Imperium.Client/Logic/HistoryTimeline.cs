using System;
using System.Collections.Generic;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>
/// Cursor over the past: any tick from the start of the game up to the horizon (the current tick), reachable in both directions, with a
/// visible window for zooming, a playback direction and speed, and stops at events. Pure presentation state; it never touches the simulation, so
/// scrubbing, zooming and replaying cannot change the running game.
/// </summary>
public sealed class HistoryTimeline
{
    public const long TicksPerMonth = 30;
    public const long TicksPerYear = 360;
    public const long StartYear = 1;
    public const long MinWindow = 30;

    private static readonly long[] TicksPerSecond = { 5, 15, 60, 180, 720 };
    private double _carry;

    public long Horizon { get; private set; }

    public long Cursor { get; private set; }

    public long RangeFrom { get; private set; }

    public long RangeTo { get; private set; }

    public long WindowFrom { get; private set; }

    public long WindowTo { get; private set; }

    public bool Playing { get; private set; }

    /// <summary>+1 plays forward, -1 plays backward.</summary>
    public int Direction { get; private set; } = 1;

    public int SpeedIndex { get; private set; } = 2;

    public bool StopAtEvents { get; set; }

    /// <summary>True when the cursor is on a past tick, not the present.</summary>
    public bool ViewingPast => Cursor < Horizon;

    public static long TickOfYear(long year) => (year - StartYear) * TicksPerYear;

    public static long YearOfTick(long tick) => tick / TicksPerYear + StartYear;

    public int SpeedCount => TicksPerSecond.Length;

    public long TicksPerSecondNow => TicksPerSecond[SpeedIndex];

    /// <summary>Called whenever the game advances. The range and window grow with it; a cursor resting on the present keeps following it.</summary>
    public void SetHorizon(long horizon)
    {
        if (horizon < 0) throw new ArgumentOutOfRangeException(nameof(horizon));
        bool following = Cursor == Horizon;
        bool fullRange = RangeFrom == 0 && RangeTo == Horizon;
        bool fullWindow = WindowFrom == 0 && WindowTo == Horizon;
        Horizon = horizon;
        if (fullRange || RangeTo > horizon) RangeTo = horizon;
        if (fullWindow || WindowTo > horizon) WindowTo = horizon;
        if (RangeFrom > RangeTo) RangeFrom = RangeTo;
        if (WindowFrom > WindowTo) WindowFrom = WindowTo;
        if (following || Cursor > horizon) Cursor = horizon;
        Cursor = Math.Clamp(Cursor, RangeFrom, RangeTo);
    }

    public void Seek(long tick)
    {
        Cursor = Math.Clamp(tick, RangeFrom, RangeTo);
        EnsureVisible();
    }

    public void SeekYear(long year) => Seek(TickOfYear(year));

    public void Start() => Seek(RangeFrom);

    public void End() => Seek(RangeTo);

    public void Step(long ticks) => Seek(checked(Cursor + ticks));

    public void StepMonths(int months) => Step(months * TicksPerMonth);

    public void StepYears(int years) => Step(years * TicksPerYear);

    /// <summary>Jumps to the date of an event and stops any playback there.</summary>
    public void JumpTo(HistoryEventView e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Playing = false;
        _carry = 0;
        Seek(e.Tick + 1);
    }

    /// <summary>The nearest tick strictly before the cursor in <paramref name="eventTicks"/> (sorted ascending), as a state a snapshot would show, or null.</summary>
    public long? PreviousMarker(IReadOnlyList<long> eventTicks)
    {
        long? best = null;
        foreach (long t in eventTicks)
        {
            if (t + 1 >= Cursor) break;
            best = t + 1;
        }
        return best;
    }

    public long? NextMarker(IReadOnlyList<long> eventTicks)
    {
        foreach (long t in eventTicks)
        {
            if (t + 1 > Cursor && t + 1 <= RangeTo) return t + 1;
        }
        return null;
    }

    /// <summary>Limits browsing to [from, to]. Both are clamped into 0..Horizon and ordered; the cursor and window follow.</summary>
    public void SetRange(long from, long to)
    {
        long a = Math.Clamp(Math.Min(from, to), 0, Horizon);
        long b = Math.Clamp(Math.Max(from, to), 0, Horizon);
        RangeFrom = a;
        RangeTo = b;
        WindowFrom = Math.Max(WindowFrom, a);
        WindowTo = Math.Min(WindowTo, b);
        if (WindowFrom >= WindowTo)
        {
            WindowFrom = a;
            WindowTo = b;
        }
        Cursor = Math.Clamp(Cursor, a, b);
    }

    public void ClearRange() => SetRange(0, Horizon);

    /// <summary>Zooms the visible window around <paramref name="focus"/>; a factor above 1 zooms in. The window never leaves the range or gets narrower than a month.</summary>
    public void Zoom(double factor, long focus)
    {
        if (factor <= 0 || double.IsNaN(factor) || double.IsInfinity(factor)) throw new ArgumentOutOfRangeException(nameof(factor));
        long span = Math.Max(1, WindowTo - WindowFrom);
        long target = (long)Math.Round(span / factor);
        long full = RangeTo - RangeFrom;
        target = Math.Clamp(target, Math.Min(MinWindow, full), Math.Max(full, 1));
        double ratio = span == 0 ? 0.5 : Math.Clamp((double)(focus - WindowFrom) / span, 0, 1);
        long from = focus - (long)Math.Round(target * ratio);
        long to = from + target;
        if (from < RangeFrom)
        {
            to += RangeFrom - from;
            from = RangeFrom;
        }
        if (to > RangeTo)
        {
            from -= to - RangeTo;
            to = RangeTo;
        }
        WindowFrom = Math.Max(RangeFrom, from);
        WindowTo = Math.Min(RangeTo, to);
    }

    public void ResetZoom()
    {
        WindowFrom = RangeFrom;
        WindowTo = RangeTo;
    }

    public void Pan(long ticks)
    {
        long span = WindowTo - WindowFrom;
        long from = Math.Clamp(WindowFrom + ticks, RangeFrom, Math.Max(RangeFrom, RangeTo - span));
        WindowFrom = from;
        WindowTo = from + span;
    }

    public void Play(int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if ((direction > 0 && Cursor >= RangeTo) || (direction < 0 && Cursor <= RangeFrom)) return;
        Direction = direction;
        Playing = true;
    }

    public void Pause()
    {
        Playing = false;
        _carry = 0;
    }

    public void SetSpeed(int index)
    {
        if (index < 0 || index >= TicksPerSecond.Length) throw new ArgumentOutOfRangeException(nameof(index));
        SpeedIndex = index;
    }

    /// <summary>
    /// Moves the cursor for <paramref name="deltaSeconds"/> of wall time at the chosen speed and direction. Stops at either end of the range and,
    /// when <see cref="StopAtEvents"/> is set, on the first event passed. Returns the ticks moved (signed).
    /// </summary>
    public long Advance(double deltaSeconds, IReadOnlyList<long>? eventTicks = null)
    {
        if (!Playing || deltaSeconds <= 0) return 0;
        _carry += deltaSeconds * TicksPerSecond[SpeedIndex];
        long whole = (long)_carry;
        _carry -= whole;
        if (whole == 0) return 0;
        long from = Cursor;
        long target = Direction > 0 ? Math.Min(RangeTo, from + whole) : Math.Max(RangeFrom, from - whole);
        if (StopAtEvents && eventTicks is not null)
        {
            long? stop = Direction > 0 ? FirstMarkerIn(eventTicks, from, target) : LastMarkerIn(eventTicks, target, from);
            if (stop is { } s)
            {
                target = s;
                Playing = false;
                _carry = 0;
            }
        }
        Cursor = target;
        if (Cursor == RangeTo && Direction > 0 || Cursor == RangeFrom && Direction < 0)
        {
            Playing = false;
            _carry = 0;
        }
        EnsureVisible();
        return Cursor - from;
    }

    private static long? FirstMarkerIn(IReadOnlyList<long> ticks, long exclusiveFrom, long inclusiveTo)
    {
        foreach (long t in ticks)
        {
            long shown = t + 1;
            if (shown > exclusiveFrom && shown <= inclusiveTo) return shown;
        }
        return null;
    }

    private static long? LastMarkerIn(IReadOnlyList<long> ticks, long inclusiveFrom, long exclusiveTo)
    {
        long? found = null;
        foreach (long t in ticks)
        {
            long shown = t + 1;
            if (shown >= inclusiveFrom && shown < exclusiveTo) found = shown;
            if (shown >= exclusiveTo) break;
        }
        return found;
    }

    private void EnsureVisible()
    {
        if (Cursor >= WindowFrom && Cursor <= WindowTo) return;
        long span = WindowTo - WindowFrom;
        WindowFrom = Math.Clamp(Cursor < WindowFrom ? Cursor : Cursor - span, RangeFrom, Math.Max(RangeFrom, RangeTo - span));
        WindowTo = WindowFrom + span;
    }
}
