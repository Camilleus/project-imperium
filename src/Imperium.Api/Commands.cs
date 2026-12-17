namespace Imperium.Api;

/// <summary>Every request to change the world. Commands are the only way to mutate simulation state.</summary>
public abstract record Command;

/// <summary>A command issued by a registered controller (human or AI) through <see cref="ISimHost.Submit"/>. The issuer must hold a grant on the target.</summary>
public abstract record ControllerCommand(ControllerId Issuer) : Command;

/// <summary>Sets the country's tax rate in basis points of every wage paid (0..<see cref="Limits.MaxTaxBasisPoints"/>). Needs <see cref="Permission.Sovereign"/>.</summary>
public sealed record SetTaxRate(ControllerId Issuer, CountryId Country, int BasisPoints) : ControllerCommand(Issuer);

/// <summary>Sets the share of the treasury paid out to households every month, in permille (0..<see cref="Limits.MaxPublicSpendingPermille"/>). Needs <see cref="Permission.Sovereign"/>.</summary>
public sealed record SetPublicSpending(ControllerId Issuer, CountryId Country, int Permille) : ControllerCommand(Issuer);

/// <summary>
/// Sets the government purchase policy: every month the treasury may spend up to <paramref name="BudgetPermille"/> of its balance (0..<see cref="Limits.MaxPurchaseBudgetPermille"/>) on the goods in
/// <paramref name="GoodsMask"/> (bit <c>good id - 1</c>), delivered to the country's households. Only goods a household segment needs may be selected. Needs <see cref="Permission.Sovereign"/>.
/// </summary>
public sealed record SetGovernmentPurchases(ControllerId Issuer, CountryId Country, int BudgetPermille, int GoodsMask) : ControllerCommand(Issuer);

/// <summary>A command only the authoritative host may apply. It is deliberately not accepted by <see cref="ISimHost.Submit"/>.</summary>
public abstract record SystemCommand : Command;

public sealed record RegisterController(ControllerId Controller, ControllerKind Kind) : SystemCommand;

public sealed record GrantControl(ControllerId Controller, CountryId Country, Permission Permissions) : SystemCommand;

public sealed record RevokeControl(ControllerId Controller, CountryId Country) : SystemCommand;

public enum ControllerKind
{
    Human = 1,
    Ai = 2,
    Observer = 3,
}

/// <summary>What a grant allows on its target country. M1 defines one permission; the flag layout leaves room for narrower grants.</summary>
[System.Flags]
public enum Permission
{
    None = 0,
    Sovereign = 1,
}

public static class Limits
{
    public const int MaxTaxBasisPoints = 4000;

    public const int MaxPublicSpendingPermille = 1000;

    public const int MaxPurchaseBudgetPermille = 1000;
}

public enum Reject
{
    None = 0,
    UnsupportedCommand = 1,
    NotAuthorized = 2,
    UnknownTarget = 3,
    OutOfRange = 4,
    UnknownController = 5,
    Conflict = 6,
}

/// <summary>
/// Outcome of one submitted command. Exactly one result exists per request: it is produced when the command is
/// applied in the Input phase (<see cref="Reason"/> = None) or rejected, at submission or at application.
/// <see cref="Tick"/> is the tick at which the outcome was decided.
/// </summary>
public readonly record struct CommandResult(long RequestId, Reject Reason, long Tick)
{
    public bool Accepted => Reason == Reject.None;
}
