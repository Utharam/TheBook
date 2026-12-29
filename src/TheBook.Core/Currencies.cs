using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// One currency in a book's currency master. Default currencies are seeded on
/// book creation/migration; custom currencies can be added later. The book's
/// base/reporting currency is always enabled and cannot be disabled.
/// </summary>
public sealed record CurrencyInfo(
    string Code,
    string Name,
    int DecimalPlaces,
    bool IsEnabled,
    bool IsDefault = false);

/// <summary>
/// The built-in set of currencies seeded into every new or upgraded book:
/// INR, USD, EUR, GBP, AED and common Middle-East currencies.
/// </summary>
public static class CurrencyCatalog
{
    public static IReadOnlyList<CurrencyInfo> Defaults { get; } =
    [
        new("INR", "Indian Rupee", 2, true, true),
        new("USD", "US Dollar", 2, true, true),
        new("EUR", "Euro", 2, true, true),
        new("GBP", "British Pound Sterling", 2, true, true),
        new("AED", "UAE Dirham", 2, true, true),
        new("SAR", "Saudi Riyal", 2, true, true),
        new("QAR", "Qatari Riyal", 2, true, true),
        new("KWD", "Kuwaiti Dinar", 3, true, true),
        new("BHD", "Bahraini Dinar", 3, true, true),
        new("OMR", "Omani Rial", 3, true, true),
        new("JOD", "Jordanian Dinar", 3, true, true),
        new("EGP", "Egyptian Pound", 2, true, true),
    ];

    private static readonly Dictionary<string, CurrencyInfo> ByCode =
        Defaults.ToDictionary(currency => currency.Code, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the code is exactly three ASCII letters (stored upper-case).</summary>
    public static bool IsValidCode(string? code) =>
        code is { Length: 3 } &&
        code.All(character => character is >= 'A' and <= 'Z');

    /// <summary>Normalizes and validates a currency code; returns null when invalid.</summary>
    public static string? NormalizeCode(string? code)
    {
        var normalized = code?.Trim().ToUpperInvariant();
        return IsValidCode(normalized) ? normalized : null;
    }

    /// <summary>Returns catalog metadata for a default currency, if known.</summary>
    public static CurrencyInfo? FindDefault(string? code) =>
        code is not null && ByCode.TryGetValue(code.Trim(), out var currency) ? currency : null;

    /// <summary>Human-readable name for a known default currency, or the code itself.</summary>
    public static string DefaultName(string code) =>
        FindDefault(code)?.Name ?? code;

    /// <summary>Default decimal places for a known currency (3 for Gulf dinars, otherwise 2).</summary>
    public static int DefaultDecimalPlaces(string code) =>
        FindDefault(code)?.DecimalPlaces ?? 2;

    /// <summary>Formats a positive foreign-major amount at its currency scale.</summary>
    public static string FormatMajor(decimal amount, int scale) =>
        amount.ToString("F" + scale.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
