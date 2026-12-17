using Imperium.Core.Numerics;

namespace Imperium.Sim;

/// <summary>Marker for <c>Id&lt;Country&gt;</c>.</summary>
public readonly struct Country
{
}

internal struct CountryRow
{
    public string Name;
    public int TaxBasisPoints;
    public int SpendingPermille;
    public int PurchaseBudgetPermille;
    public int PurchaseGoodsMask;
}

/// <summary>Immutable copy of a country's state; never aliases simulation storage.</summary>
public readonly record struct CountryInfo(int Id, string Name, int TaxBasisPoints, Money Treasury, int PublicSpendingPermille = 0, int PurchaseBudgetPermille = 0, int PurchaseGoodsMask = 0);

public readonly record struct ControllerInfo(int Id, ControllerKind Kind);

public readonly record struct GrantInfo(int Controller, int CountryId, Permissions Permissions);
