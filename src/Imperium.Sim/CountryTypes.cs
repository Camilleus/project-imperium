using Imperium.Core.Numerics;

namespace Imperium.Sim;

/// <summary>Marker for <c>Id&lt;Country&gt;</c>.</summary>
public readonly struct Country
{
}

internal struct CountryRow
{
    public string Name;
    public int Controller;
    public int TaxBasisPoints;
    public Money TaxBase;
    public Money Treasury;
}

/// <summary>Immutable copy of a country's state; never aliases simulation storage.</summary>
public readonly record struct CountryInfo(int Id, string Name, int Controller, int TaxBasisPoints, Money Treasury);
