using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// Parses a money input shown to the user (major units) into the integer minor
/// units used by the ledger. Negative values are rejected: the debit/credit
/// side carries the direction. An amount with more precision than the book
/// supports is rejected rather than silently rounded.
/// </summary>
public static class OpeningBalanceAmount
{
    public static bool TryParseMinor(
        string? text,
        int decimalPlaces,
        IFormatProvider provider,
        out long amountMinor)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (decimalPlaces is < 0 or > 4)
        {
            throw new ArgumentOutOfRangeException(
                nameof(decimalPlaces), decimalPlaces, "Decimal places must be between 0 and 4.");
        }

        amountMinor = 0;
        if (string.IsNullOrWhiteSpace(text) ||
            !decimal.TryParse(text, NumberStyles.Number, provider, out var major) ||
            major < 0)
        {
            return false;
        }

        var factor = 1m;
        for (var i = 0; i < decimalPlaces; i++)
        {
            factor *= 10m;
        }

        try
        {
            var scaled = major * factor;
            if (decimal.Truncate(scaled) != scaled)
            {
                return false;
            }

            amountMinor = checked((long)scaled);
            return true;
        }
        catch (OverflowException)
        {
            amountMinor = 0;
            return false;
        }
    }
}
