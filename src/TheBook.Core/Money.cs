using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// An exact amount held as integer minor units at a fixed scale (0-4 decimal places).
/// </summary>
public readonly record struct Money(long MinorUnits, int Scale, string Currency)
{
    private const int MaxScale = 4;

    public static Money FromMajor(decimal major, int scale, string currency)
    {
        ValidateScale(scale);

        var rounded = decimal.Round(major, scale, MidpointRounding.AwayFromZero);
        return new Money(checked((long)(rounded * ScaleFactor(scale))), scale, currency);
    }

    public decimal ToMajor() => MinorUnits / ScaleFactor(Scale);

    public Money Add(Money other)
    {
        if (Scale != other.Scale)
            throw new ArgumentException("Both amounts must use the same scale.", nameof(other));
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
            throw new ArgumentException("Both amounts must use the same currency.", nameof(other));

        return this with { MinorUnits = checked(MinorUnits + other.MinorUnits) };
    }

    public Money Negate() => this with { MinorUnits = checked(-MinorUnits) };

    public static Money Zero(int scale, string currency)
    {
        ValidateScale(scale);
        return new Money(0, scale, currency);
    }

    public string Format(CultureInfo culture) => ToMajor().ToString("N" + Scale, culture);

    /// <summary>10^<paramref name="scale"/> as an exact decimal for minor/major conversion.</summary>
    public static decimal ScaleFactor(int scale)
    {
        var factor = 1m;
        for (var i = 0; i < scale; i++)
            factor *= 10m;
        return factor;
    }

    private static void ValidateScale(int scale)
    {
        if (scale is < 0 or > MaxScale)
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Scale must be between 0 and 4.");
    }
}
