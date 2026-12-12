namespace Imperium.Api;

/// <summary>Identifies a human or scripted controller. Values are positive; 0 means "no player" (AI-controlled).</summary>
public readonly record struct PlayerId(int Value);

/// <summary>Stable entity identifier. Allocated once per country and never reused within a world.</summary>
public readonly record struct CountryId(int Value);

public readonly record struct ProvinceId(int Value);

public readonly record struct SettlementId(int Value);

public readonly record struct GoodId(int Value);
