namespace Imperium.Api;

/// <summary>A request to change the world. Commands are the only way to mutate simulation state.</summary>
public abstract record Command(PlayerId Issuer);

/// <summary>Sets the country's tax rate in basis points of its tax base (0..<see cref="Limits.MaxTaxBasisPoints"/>).</summary>
public sealed record SetTaxRate(PlayerId Issuer, CountryId Country, int BasisPoints) : Command(Issuer);

public static class Limits
{
    public const int MaxTaxBasisPoints = 4000;
}

public enum Reject
{
    None = 0,
    UnsupportedCommand = 1,
    NotController = 2,
    UnknownTarget = 3,
    OutOfRange = 4,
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
