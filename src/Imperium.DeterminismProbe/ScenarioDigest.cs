using System.Collections.Generic;
using Imperium.Core.Entities;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;

namespace Imperium.DeterminismProbe;

public readonly record struct ScenarioHeader(
    long Tick, Fixed Weather, Money Crown, long Famines, long Revolts, long Chronicle, long Trades, long Foundings, long Abandonments,
    int SettlementLastId, int MerchantLastId);

/// <summary>Everything the per-tick hash covers. Entities are listed in ascending id order, as <c>Table.AliveIds</c> yields them.</summary>
public sealed record ScenarioSnapshot(
    ScenarioHeader Header,
    IReadOnlyList<KeyValuePair<Id<SettlementKind>, Settlement>> Settlements,
    IReadOnlyList<KeyValuePair<Id<MerchantKind>, Merchant>> Merchants);

public static class ScenarioDigest
{
    public static ulong Compute(ScenarioSnapshot snapshot)
    {
        ScenarioHeader header = snapshot.Header;
        var h = new StateHasher();
        h.Add(header.Tick);
        h.Add(header.Weather);
        h.Add(header.Crown);
        h.Add(header.Famines);
        h.Add(header.Revolts);
        h.Add(header.Chronicle);
        h.Add(header.Trades);
        h.Add(header.Foundings);
        h.Add(header.Abandonments);
        h.Add(header.SettlementLastId);
        h.Add(header.MerchantLastId);
        h.Add(snapshot.Settlements.Count);
        foreach (KeyValuePair<Id<SettlementKind>, Settlement> pair in snapshot.Settlements)
        {
            Settlement s = pair.Value;
            h.Add(pair.Key.Value);
            h.Add(s.Population);
            h.Add(s.Treasury);
            h.Add(s.Grain);
            h.Add(s.Fertility);
            h.Add(s.Unrest);
            h.Add(s.Radius);
            h.Add(s.Region);
        }
        h.Add(snapshot.Merchants.Count);
        foreach (KeyValuePair<Id<MerchantKind>, Merchant> pair in snapshot.Merchants)
        {
            Merchant m = pair.Value;
            h.Add(pair.Key.Value);
            h.Add(m.Home.Value);
            h.Add(m.Cash);
            h.Add(m.Stock);
        }
        return h.Value;
    }
}
