using System;
using System.Collections.Immutable;

namespace Imperium.Sim.History;

/// <summary>
/// Stable numeric codes of historical events. Values are persistent identity: never renumber or reuse one.
/// Only types some mechanic really emits are produced today; <see cref="HistoryCatalog"/> says which.
/// </summary>
public enum HistoryEventType
{
    CountryFounded = 1,

    TaxRateChanged = 100,
    PublicSpendingChanged = 101,
    GovernmentPurchasesChanged = 102,

    ProvinceOccupied = 200,
    ProvinceLiberated = 201,
    ProvinceTransferred = 202,
    ProvinceIntegrated = 203,
}

/// <summary>Coarse grouping used by filters. Bit values form a filter mask.</summary>
[Flags]
public enum HistoryCategory
{
    None = 0,
    Country = 1,
    Policy = 2,
    Territory = 4,
    All = Country | Policy | Territory,
}

public enum HistoryImportance
{
    Minor = 0,
    Notable = 1,
    Major = 2,
    Epochal = 3,
}

/// <summary>Who may read an event: everybody, or only the controllers of its primary country (viewer scoping, ADR-0018).</summary>
public enum HistoryVisibility
{
    Public = 0,
    Owner = 1,
}

/// <summary>One named integer fact of an event (for example the old and new tax rate). Keys are fixed per event type and schema version.</summary>
public readonly record struct HistoryField(string Key, long Value);

/// <summary>
/// A fact the simulation itself established. <see cref="Id"/> is allocated once, in publication order starting at 1, and never reused;
/// events are never edited or removed. The registry is rebuilt bit-identically by replaying the command log, so ids are stable for as long as the
/// world identity (manifest hash) is the same. A multi-country fact is ONE event; other countries' chronicles reference it through
/// <see cref="SecondaryCountryIds"/>. Province, ruler and war references are empty or zero when the mechanic does not exist.
/// </summary>
public sealed record HistoryEvent(
    long Id,
    long Tick,
    HistoryEventType Type,
    HistoryImportance Importance,
    int PrimaryCountryId,
    ImmutableArray<int> SecondaryCountryIds,
    ImmutableArray<int> ProvinceIds,
    ImmutableArray<int> RulerIds,
    long RelatedWarId,
    long CauseEventId,
    ImmutableArray<HistoryField> Data,
    int SchemaVersion)
{
    public long Field(string key)
    {
        foreach (HistoryField f in Data)
        {
            if (f.Key == key) return f.Value;
        }
        throw new ArgumentException($"Event {Type} has no field '{key}'", nameof(key));
    }

    public bool TryField(string key, out long value)
    {
        foreach (HistoryField f in Data)
        {
            if (f.Key == key)
            {
                value = f.Value;
                return true;
            }
        }
        value = 0;
        return false;
    }

    internal void AddTo(ref Imperium.Core.Hashing.StateHasher hasher)
    {
        hasher.Add(Id);
        hasher.Add(Tick);
        hasher.Add((int)Type);
        hasher.Add((int)Importance);
        hasher.Add(PrimaryCountryId);
        hasher.Add(SecondaryCountryIds.Length);
        foreach (int c in SecondaryCountryIds) hasher.Add(c);
        hasher.Add(ProvinceIds.Length);
        foreach (int p in ProvinceIds) hasher.Add(p);
        hasher.Add(RulerIds.Length);
        foreach (int r in RulerIds) hasher.Add(r);
        hasher.Add(RelatedWarId);
        hasher.Add(CauseEventId);
        hasher.Add(Data.Length);
        foreach (HistoryField f in Data)
        {
            hasher.Add(f.Key.Length);
            foreach (char ch in f.Key) hasher.Add((int)ch);
            hasher.Add(f.Value);
        }
        hasher.Add(SchemaVersion);
    }
}

/// <summary>Static facts about each event type: its category, visibility, default importance, and whether a mechanic emits it yet.</summary>
public static class HistoryCatalog
{
    public readonly record struct Entry(HistoryCategory Category, HistoryVisibility Visibility, HistoryImportance Importance, int SchemaVersion, bool Emitted);

    public static Entry Of(HistoryEventType type) => type switch
    {
        HistoryEventType.CountryFounded => new(HistoryCategory.Country, HistoryVisibility.Public, HistoryImportance.Major, 1, true),
        HistoryEventType.TaxRateChanged => new(HistoryCategory.Policy, HistoryVisibility.Owner, HistoryImportance.Minor, 1, true),
        HistoryEventType.PublicSpendingChanged => new(HistoryCategory.Policy, HistoryVisibility.Owner, HistoryImportance.Minor, 1, true),
        HistoryEventType.GovernmentPurchasesChanged => new(HistoryCategory.Policy, HistoryVisibility.Owner, HistoryImportance.Minor, 1, true),
        HistoryEventType.ProvinceOccupied => new(HistoryCategory.Territory, HistoryVisibility.Public, HistoryImportance.Notable, 1, false),
        HistoryEventType.ProvinceLiberated => new(HistoryCategory.Territory, HistoryVisibility.Public, HistoryImportance.Notable, 1, false),
        HistoryEventType.ProvinceTransferred => new(HistoryCategory.Territory, HistoryVisibility.Public, HistoryImportance.Major, 1, false),
        HistoryEventType.ProvinceIntegrated => new(HistoryCategory.Territory, HistoryVisibility.Public, HistoryImportance.Notable, 1, false),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
