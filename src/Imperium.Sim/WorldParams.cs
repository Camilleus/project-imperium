using System.Collections.Immutable;

namespace Imperium.Sim;

/// <summary>Controller player <c>Players[i]</c> controls country <c>i + 1</c>. Player ids must be positive and distinct.</summary>
public sealed record WorldParams(ulong Seed, int CountryCount, ImmutableArray<int> Players);
