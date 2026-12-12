using System.Collections.Immutable;

namespace Imperium.Sim.World;

/// <summary>Definition of a tradable good. Ids are 1-based and fixed by the content table.</summary>
public sealed record GoodInfo(int Id, string Key, string Name, bool IsRaw);

/// <summary>A natural resource in a province. <see cref="Richness"/> is 1..<see cref="WorldGenerator.MaxRichness"/>.</summary>
public sealed record DepositInfo(int GoodId, int Richness);

public sealed record ProvinceInfo(
    int Id,
    string Name,
    int Owner,
    string Terrain,
    bool Coastal,
    bool HasRiver,
    int CenterX,
    int CenterY,
    int CellCount,
    int Population,
    ImmutableArray<int> Neighbours,
    ImmutableArray<int> Settlements,
    ImmutableArray<DepositInfo> Deposits);

public sealed record SettlementInfo(int Id, string Name, int Province, string Kind, int Population, int X, int Y);

/// <summary>Row-major grid of province ids (1-based); cell (x, y) is at index <c>y * Width + x</c>.</summary>
public sealed record WorldMap(int Width, int Height, ImmutableArray<int> CellProvince);

/// <summary>Immutable result of world generation. Never aliases mutable simulation state.</summary>
public sealed record WorldInfo(
    WorldMap Map,
    ImmutableArray<GoodInfo> Goods,
    ImmutableArray<ProvinceInfo> Provinces,
    ImmutableArray<SettlementInfo> Settlements);
