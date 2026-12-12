using System.Collections.Generic;
using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>Parameters of a new world. Player <c>i</c> (1-based, in order) controls country <c>i</c>; remaining countries are AI-controlled.</summary>
public sealed record NewWorldOptions(ulong Seed, int CountryCount, ImmutableArray<PlayerId> Players);

public interface ISimHost
{
    long Tick { get; }

    /// <summary>Immutable; replaced after every <see cref="Advance"/>.</summary>
    WorldSnapshot Snapshot { get; }

    /// <summary>Queues a command and returns its request id (strictly increasing). Applied in the Input phase of the next tick, in request order.</summary>
    long Submit(Command command);

    /// <summary>Runs exactly <paramref name="ticks"/> ticks. No wall-clock time is involved.</summary>
    void Advance(int ticks);

    /// <summary>Returns and clears results produced since the last call, ordered by the tick they were decided and then by request id.</summary>
    IReadOnlyList<CommandResult> DrainResults();
}
