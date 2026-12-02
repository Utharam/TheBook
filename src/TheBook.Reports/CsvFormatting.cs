using System.Globalization;

namespace TheBook.Reports;

/// <summary>
/// Stable CSV conventions shared by the report renderers: invariant dates and amounts,
/// CRLF records, and minimal RFC 4180 quoting.
/// </summary>
internal static class CsvFormatting
{
    public const string NewLine = "\r\n";

    public static string Date(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Amount(long minorUnits, int decimalPlaces)
    {
        var factor = 1m;
        for (var i = 0; i < decimalPlaces; i++)
            factor *= 10m;

        return (minorUnits / factor).ToString(
            "F" + decimalPlaces.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }

    public static string Field(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
            return value;

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
