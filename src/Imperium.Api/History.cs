using System;
using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>Numeric codes are the simulation's persistent event codes; never renumber.</summary>
public enum HistoryEventKind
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

[Flags]
public enum HistoryCategories
{
    None = 0,
    Country = 1,
    Policy = 2,
    Territory = 4,
    All = Country | Policy | Territory,
}

public enum HistoryImportanceLevel
{
    Minor = 0,
    Notable = 1,
    Major = 2,
    Epochal = 3,
}

public sealed record HistoryFieldView(string Key, long Value);

/// <summary>
/// A historical fact. One event, however many countries it concerns: the primary country is the actor, the secondary ones are affected parties.
/// Empty province, ruler lists and zero war or cause ids mean the mechanic does not exist or the event has none.
/// </summary>
public sealed record HistoryEventView(
    long Id,
    long Tick,
    long Year,
    int Month,
    int Day,
    HistoryEventKind Kind,
    HistoryCategories Category,
    HistoryImportanceLevel Importance,
    CountryId Primary,
    ImmutableArray<CountryId> Secondary,
    ImmutableArray<ProvinceId> Provinces,
    ImmutableArray<int> Rulers,
    long RelatedWarId,
    long CauseEventId,
    ImmutableArray<HistoryFieldView> Data,
    int SchemaVersion);

/// <summary>Which events to list. A zero id means "any"; ticks are inclusive. Events come back in publication order.</summary>
public sealed record HistoryFilter
{
    public long FromTick { get; init; }

    public long ToTick { get; init; } = long.MaxValue;

    public HistoryCategories Categories { get; init; } = HistoryCategories.All;

    public CountryId Country { get; init; }

    public ProvinceId Province { get; init; }

    public int Ruler { get; init; }

    public HistoryImportanceLevel MinImportance { get; init; }

    public int Skip { get; init; }

    public int Limit { get; init; } = 200;
}

/// <summary>One page of events. <see cref="Total"/> counts every match, ignoring paging.</summary>
public sealed record HistoryPage(long Horizon, int Total, ImmutableArray<HistoryEventView> Events);

/// <summary>Holdings of one province: formal owner, military controller, and whether the owner has administratively integrated it. Owner and controller differ while occupied.</summary>
public sealed record ProvinceHoldingView(ProvinceId Province, CountryId Owner, CountryId Controller, bool Integrated);

/// <summary>The political map as a snapshot taken at <see cref="Tick"/> shows it: every event with a smaller tick is included.</summary>
public sealed record PoliticalMapView(long Tick, ImmutableArray<ProvinceHoldingView> Provinces);

public sealed record ProvinceChangeView(long Tick, long Year, int Month, int Day, long EventId, HistoryEventKind Kind, ProvinceHoldingView Before, ProvinceHoldingView After);

/// <summary>Holdings at genesis plus every later change, oldest first.</summary>
public sealed record ProvinceHistoryView(ProvinceHoldingView Genesis, ImmutableArray<ProvinceChangeView> Changes);

/// <summary>Events summed over a span of ticks, so a very long timeline can be drawn with a bounded number of markers.</summary>
public sealed record HistoryBucketView(long StartTick, int Count, HistoryImportanceLevel TopImportance, long FirstEventId);

/// <summary>
/// Read-only exploration of the past. Everything returned is immutable and derived from the append-only history register; asking never changes the
/// running game, its state hash, its random streams or its command log. Events visible to <c>viewer</c> only: policy facts of other countries are private.
/// </summary>
public interface IHistoryBrowser
{
    /// <summary>The newest tick that can be browsed: the current tick. The past is tick 0 up to this value.</summary>
    long Horizon { get; }

    HistoryPage Events(ControllerId viewer, HistoryFilter filter);

    HistoryEventView? Event(ControllerId viewer, long id);

    /// <summary>Throws for a tick outside 0..<see cref="Horizon"/>; the future is unknown.</summary>
    PoliticalMapView PoliticalMapAt(ControllerId viewer, long tick);

    ProvinceHistoryView ProvinceHistory(ControllerId viewer, ProvinceId province);

    ImmutableArray<HistoryBucketView> Buckets(ControllerId viewer, HistoryFilter filter, long bucketTicks);
}
