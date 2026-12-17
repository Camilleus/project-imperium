using System;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>Auto-pause: after time advances, finds the first recorded event at or above a chosen importance that happened in the span just run.</summary>
public static class EventPause
{
    /// <param name="fromTick">First tick of the span that was just simulated.</param>
    /// <param name="toTick">The tick the game is at now (the span is <c>[fromTick, toTick - 1]</c>).</param>
    public static HistoryEventView? FirstIn(IHistoryBrowser history, ControllerId viewer, long fromTick, long toTick, HistoryImportanceLevel minimum)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (toTick <= fromTick) return null;
        HistoryPage page = history.Events(viewer, new HistoryFilter { FromTick = fromTick, ToTick = toTick - 1, MinImportance = minimum, Limit = 1 });
        return page.Events.IsEmpty ? null : page.Events[0];
    }
}
