using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>Immutable view of one country. Money is raw milli-units (1000 = one unit).</summary>
public sealed record CountryView(CountryId Id, string Name, PlayerId? Controller, long TreasuryMilli, int TaxBasisPoints);

/// <summary>Immutable view of the world at a tick boundary. Never aliases simulation state.</summary>
public sealed record WorldSnapshot(
    long Tick,
    long Year,
    int Month,
    int Day,
    ulong Seed,
    ulong StateHash,
    ImmutableArray<CountryView> Countries,
    MapView Map,
    ImmutableArray<GoodView> Goods,
    ImmutableArray<ProvinceView> Provinces,
    ImmutableArray<SettlementView> Settlements);
