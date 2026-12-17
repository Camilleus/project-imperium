using System.Collections.Immutable;

namespace Imperium.Sim;

/// <summary>
/// Human controller <c>Players[i]</c> controls country <c>i + 1</c>; every remaining country gets one AI controller with the next free id.
/// Player ids must be positive and distinct. A null <see cref="Ruleset"/> means <see cref="Sim.Ruleset.HistoricalM1"/>.
/// </summary>
public sealed record WorldParams(ulong Seed, int CountryCount, ImmutableArray<int> Players, Ruleset? Ruleset = null)
{
    /// <summary>Also registers one Observer controller (no grants, no country), after every AI controller.</summary>
    public bool Spectator { get; init; }
}
