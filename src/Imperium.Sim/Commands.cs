using System;

namespace Imperium.Sim;

public enum ControllerKind
{
    Human = 1,
    Ai = 2,

    /// <summary>Watches the world. Holds no grants and can never be granted any: every command it issues is refused by authorization.</summary>
    Observer = 3,
}

[Flags]
public enum Permissions
{
    None = 0,
    Sovereign = 1,
}

/// <summary>Anything the Input phase can apply.</summary>
public abstract record SimInput;

/// <summary>Issued by a registered controller; authorized against that controller's grants.</summary>
public abstract record SimCommand(int Issuer) : SimInput;

/// <summary>Tax withheld from wages, in basis points of each wage payment.</summary>
public sealed record SetTaxRateCommand(int Issuer, int CountryId, int BasisPoints) : SimCommand(Issuer);

/// <summary>Share of the treasury paid out to the country's households every month, in permille.</summary>
public sealed record SetPublicSpendingCommand(int Issuer, int CountryId, int Permille) : SimCommand(Issuer);

/// <summary>
/// Government purchases: each month the treasury may spend up to <see cref="BudgetPermille"/> of its balance (a thirtieth per day) on the goods in <see cref="GoodsMask"/> (bit <c>good id - 1</c>).
/// Only goods some household segment needs are allowed, because purchased goods are delivered to the country's households.
/// </summary>
public sealed record SetGovernmentPurchasesCommand(int Issuer, int CountryId, int BudgetPermille, int GoodsMask) : SimCommand(Issuer);

/// <summary>Issued only by the authoritative host; has no issuer and bypasses grants, never rule validation.</summary>
public abstract record SimSystemCommand : SimInput;

public sealed record RegisterControllerCommand(int Controller, ControllerKind Kind) : SimSystemCommand;

public sealed record GrantControlCommand(int Controller, int CountryId, Permissions Permissions) : SimSystemCommand;

public sealed record RevokeControlCommand(int Controller, int CountryId) : SimSystemCommand;

public enum SimReject
{
    None = 0,
    UnsupportedCommand = 1,
    NotAuthorized = 2,
    UnknownTarget = 3,
    OutOfRange = 4,
    UnknownController = 5,
    Conflict = 6,
}
