using Imperium.Core.Entities;
using Imperium.Core.Numerics;

namespace Imperium.DeterminismProbe;

public struct SettlementKind
{
}

public struct MerchantKind
{
}

public struct Settlement
{
    public long Population;
    public Money Treasury;
    public Quantity Grain;
    public Fixed Fertility;
    public Fixed Unrest;
    public Fixed Radius;
    public int Region;
}

public struct Merchant
{
    public Id<SettlementKind> Home;
    public Money Cash;
    public Quantity Stock;
}

public readonly record struct FamineEvent(Id<SettlementKind> Settlement);

public readonly record struct RevoltEvent(Id<SettlementKind> Settlement);

public readonly record struct ChronicleEvent(long Tick, int Kind);
