using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// Pure foreign-exchange conversion and invariant rate text helpers.
/// The rate is always expressed as <b>base-currency units per 1 foreign-currency
/// unit</b> (for example, 83.5025 INR per 1 USD), so
/// <c>base_major = fx_major * fx_rate</c>. All arithmetic uses <see cref="decimal"/>
/// only — never <see cref="float"/> or <see cref="double"/> — and converts once
/// with <see cref="MidpointRounding.AwayFromZero"/>.
/// </summary>
public static class FxConversion
{
    public const int MinScale = 0;
    public const int MaxScale = 4;

    /// <summary>
    /// Converts signed foreign-currency minor units to signed base-currency minor
    /// units, rounding once halfway away from zero. The sign is preserved.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The foreign amount is zero, a scale is outside 0..4, or the rate is not positive.
    /// </exception>
    /// <exception cref="OverflowException">The converted amount does not fit in a <see cref="long"/>.</exception>
    public static long ToBaseMinor(long fxAmountMinor, int fxScale, decimal fxRate, int baseScale)
    {
        if (fxAmountMinor == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fxAmountMinor), fxAmountMinor, "Foreign amount must not be zero.");
        }

        if (fxScale is < MinScale or > MaxScale)
        {
            throw new ArgumentOutOfRangeException(nameof(fxScale), fxScale, "Scale must be between 0 and 4.");
        }

        if (baseScale is < MinScale or > MaxScale)
        {
            throw new ArgumentOutOfRangeException(nameof(baseScale), baseScale, "Scale must be between 0 and 4.");
        }

        if (fxRate <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(fxRate), fxRate, "FX rate must be positive.");
        }

        var fxMajor = fxAmountMinor / Money.ScaleFactor(fxScale);
        var baseMajor = fxMajor * fxRate;
        var roundedBaseMajor = decimal.Round(baseMajor, baseScale, MidpointRounding.AwayFromZero);
        return checked((long)(roundedBaseMajor * Money.ScaleFactor(baseScale)));
    }

    /// <summary>
    /// Parses an invariant-culture rate string that is strictly positive.
    /// </summary>
    public static bool TryParseRate(string? text, out decimal rate)
    {
        rate = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        const NumberStyles styles =
            NumberStyles.AllowDecimalPoint
            | NumberStyles.AllowLeadingSign
            | NumberStyles.AllowLeadingWhite
            | NumberStyles.AllowTrailingWhite;
        if (!decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0m)
        {
            return false;
        }

        rate = parsed;
        return true;
    }

    /// <summary>Parses a positive invariant-culture rate string.</summary>
    /// <exception cref="FormatException">The text is not a positive invariant decimal.</exception>
    public static decimal ParseRate(string? text) =>
        TryParseRate(text, out var rate)
            ? rate
            : throw new FormatException($"'{text}' is not a positive invariant decimal FX rate.");

    /// <summary>Formats a positive rate using the invariant culture.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The rate is not positive.</exception>
    public static string FormatRate(decimal rate)
    {
        if (rate <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), rate, "FX rate must be positive.");
        }

        return rate.ToString(CultureInfo.InvariantCulture);
    }
}
