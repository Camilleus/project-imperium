using System.Collections.Generic;
using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>Parameters of a new world. Human controller <c>Players[i]</c> controls country <c>i+1</c>; every remaining country gets one AI controller with the next free id. A null <see cref="RulesetKey"/> selects the default ruleset; an unknown key is rejected.</summary>
public sealed record NewWorldOptions(ulong Seed, int CountryCount, ImmutableArray<ControllerId> Players, string? RulesetKey = null)
{
    /// <summary>Spectator session: no human controller, every country AI-governed, one Observer controller with no grants. <see cref="Players"/> must then be empty.</summary>
    public bool Spectator { get; init; }
}

public interface ISimHost
{
    long Tick { get; }

    /// <summary>Read-only browsing of everything that has happened so far. Never changes the game.</summary>
    IHistoryBrowser History { get; }

    /// <summary>The world as <paramref name="viewer"/> may see it. Immutable; never exposes other controllers' grants. Throws for an unregistered viewer.</summary>
    WorldSnapshot SnapshotFor(ControllerId viewer);

    /// <summary>Queues a controller command and returns its request id (strictly increasing). Applied in the Input phase of the next tick, in request order.</summary>
    long Submit(ControllerCommand command);

    /// <summary>Runs exactly <paramref name="ticks"/> ticks. No wall-clock time is involved.</summary>
    void Advance(int ticks);

    /// <summary>Returns and clears results produced since the last call, ordered by the tick they were decided and then by request id.</summary>
    IReadOnlyList<CommandResult> DrainResults();
}
