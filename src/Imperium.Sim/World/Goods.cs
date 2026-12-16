using System.Collections.Immutable;

namespace Imperium.Sim.World;

/// <summary>M1 goods table, shaped like the future JSON definitions (stable key, id assigned by position).</summary>
public static class Goods
{
    public const int Grain = 1;
    public const int Fish = 2;
    public const int Wood = 3;
    public const int Stone = 4;
    public const int Ore = 5;
    public const int Wool = 6;
    public const int Bread = 7;
    public const int Cloth = 8;
    public const int Iron = 9;
    public const int Tools = 10;
    public const int Furniture = 11;
    public const int Wine = 12;

    public static readonly ImmutableArray<GoodInfo> All = ImmutableArray.Create(
        new GoodInfo(1, "good.grain", "Grain", true),
        new GoodInfo(2, "good.fish", "Fish", true),
        new GoodInfo(3, "good.wood", "Wood", true),
        new GoodInfo(4, "good.stone", "Stone", true),
        new GoodInfo(5, "good.ore", "Ore", true),
        new GoodInfo(6, "good.wool", "Wool", true),
        new GoodInfo(7, "good.bread", "Bread", false),
        new GoodInfo(8, "good.cloth", "Cloth", false),
        new GoodInfo(9, "good.iron", "Iron", false),
        new GoodInfo(10, "good.tools", "Tools", false),
        new GoodInfo(11, "good.furniture", "Furniture", false),
        new GoodInfo(12, "good.wine", "Wine", false));
}
