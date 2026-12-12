namespace Imperium.Sim;

public abstract record SimCommand(int Issuer);

public sealed record SetTaxRateCommand(int Issuer, int CountryId, int BasisPoints) : SimCommand(Issuer);

public enum SimReject
{
    None = 0,
    UnsupportedCommand = 1,
    NotController = 2,
    UnknownTarget = 3,
    OutOfRange = 4,
}
