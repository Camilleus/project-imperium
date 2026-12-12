namespace Imperium.Api;

/// <summary>Identifies a registered controller: an actor that may issue commands. Values are positive. A controller is not a country and not a connection.</summary>
public readonly record struct ControllerId(int Value);

/// <summary>Stable entity identifier. Allocated once per country and never reused within a world.</summary>
public readonly record struct CountryId(int Value);

public readonly record struct ProvinceId(int Value);

public readonly record struct SettlementId(int Value);

public readonly record struct GoodId(int Value);
