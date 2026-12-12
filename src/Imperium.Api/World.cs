using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>A tradable good. <see cref="Key"/> is the stable content key; <see cref="Name"/> is display text.</summary>
public sealed record GoodView(GoodId Id, string Key, string Name, bool IsRaw);

/// <summary>A natural resource of a province; <see cref="Richness"/> is 1..5.</summary>
public sealed record DepositView(GoodId Good, int Richness);

/// <summary>Immutable view of one province. <see cref="Terrain"/> is a content key such as "plains".</summary>
public sealed record ProvinceView(
    ProvinceId Id,
    string Name,
    CountryId Owner,
    string Terrain,
    bool Coastal,
    bool HasRiver,
    int CenterX,
    int CenterY,
    int CellCount,
    int Population,
    ImmutableArray<ProvinceId> Neighbours,
    ImmutableArray<SettlementId> Settlements,
    ImmutableArray<DepositView> Deposits);

/// <summary>Immutable view of one settlement. <see cref="Kind"/> is "city", "town" or "village"; X and Y are map cells.</summary>
public sealed record SettlementView(SettlementId Id, string Name, ProvinceId Province, string Kind, int Population, int X, int Y);

/// <summary>Row-major grid of province ids (1-based): cell (x, y) is at <c>CellProvince[y * Width + x]</c>.</summary>
public sealed record MapView(int Width, int Height, ImmutableArray<int> CellProvince);
