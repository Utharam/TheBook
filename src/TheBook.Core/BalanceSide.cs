namespace TheBook.Core;

/// <summary>
/// Splits a signed balance into its display side. Negative minor units are a
/// debit balance, positive are a credit balance; zero carries no side marker.
/// The convention is account-type-independent, so a contra balance shows on the
/// opposite side without special cases.
/// </summary>
public static class BalanceSide
{
    public static (long Magnitude, string Side) FromSigned(long signedMinor) =>
        signedMinor < 0 ? (-signedMinor, "Dr")
        : signedMinor > 0 ? (signedMinor, "Cr")
        : (0, string.Empty);
}
