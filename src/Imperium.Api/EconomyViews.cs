using System.Collections.Immutable;

namespace Imperium.Api;

/// <summary>One population segment of a country. <see cref="Kind"/> is the ruleset content key, such as "cohort.laborer". Money is milli-units.</summary>
public sealed record CohortView(string Kind, long Population, long Employed, long CashMilli, int NeedSatisfactionPermille);

/// <summary>Market state of one good in one country. Prices are milli-units per unit of the good; quantities are milli-units of the good.</summary>
public sealed record MarketGoodView(GoodId Good, long PriceMilli, long SupplyMilli, long DemandMilli, long VolumeMilli, long StockMilli);

/// <summary>Money that moved inside a country during the last tick, by purpose.</summary>
public sealed record CountryFlowView(long WagesMilli, long TaxMilli, long PublicSpendingMilli, long DividendsMilli, long CapitalInjectionMilli, long PurchasesMilli);

/// <summary>Everything the economy exposes for one country. Derived from simulation state and never part of its hash.</summary>
public sealed record CountryEconomyView(
    CountryId Country,
    long Population,
    long Workforce,
    long Employed,
    int NeedSatisfactionPermille,
    long HouseholdCashMilli,
    long CompanyCashMilli,
    long TreasuryMilli,
    int Companies,
    ImmutableArray<CohortView> Cohorts,
    ImmutableArray<MarketGoodView> Goods,
    CountryFlowView LastTick);

/// <summary>Economy of the countries the viewer may inspect. A viewer sees only countries it controls; the server view holds all of them.</summary>
public sealed record EconomyView(ImmutableArray<CountryEconomyView> Countries);
