using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>How a country is controlled, relative to the viewer. Carries no controller ids.</summary>
public enum ControlRelation
{
    Uncontrolled = 0,
    Self = 1,
    Human = 2,
    Ai = 3,
}

/// <summary>Immutable view of one country. Money is raw milli-units (1000 = one unit).</summary>
public sealed record CountryView(CountryId Id, string Name, ControlRelation Control, long TreasuryMilli, int TaxBasisPoints, int PublicSpendingPermille = 0, int PurchaseBudgetPermille = 0, int PurchaseGoodsMask = 0);

/// <summary>Which world, scenario, ruleset and simulation-affecting content a state belongs to. Presentation data is never part of it.</summary>
public sealed record WorldIdentityView(string WorldKey, string ScenarioKey, string RulesetKey, int RulesetVersion, ulong ManifestHash);

/// <summary>Immutable view of the world at a tick boundary. Never aliases simulation state.</summary>
/// <remarks><see cref="Viewer"/> is null only in the server view.</remarks>
public sealed record WorldSnapshot(
    ControllerId? Viewer,
    long Tick,
    long Year,
    int Month,
    int Day,
    ulong Seed,
    ulong StateHash,
    WorldIdentityView Identity,
    ImmutableArray<CountryView> Countries,
    MapView Map,
    ImmutableArray<GoodView> Goods,
    ImmutableArray<ProvinceView> Provinces,
    ImmutableArray<SettlementView> Settlements)
{
    /// <summary>Null when the snapshot carries no economic detail.</summary>
    public EconomyView? Economy { get; init; }
}

public sealed record ControllerView(ControllerId Id, ControllerKind Kind);

public sealed record GrantView(ControllerId Controller, CountryId Country, Permission Permissions);

/// <summary>Authoritative full view for the host, tools and tests. Not part of <see cref="ISimHost"/>; players never receive it.</summary>
public sealed record ServerSnapshot(WorldSnapshot World, ImmutableArray<ControllerView> Controllers, ImmutableArray<GrantView> Grants);
