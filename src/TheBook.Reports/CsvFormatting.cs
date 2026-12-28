using System.Globalization;
using System.Text;

namespace TheBook.Reports;

/// <summary>
/// Stable CSV conventions shared by the report renderers: invariant dates and amounts,
/// CRLF records, minimal RFC 4180 quoting, formula-injection neutralization for text
/// fields, and UTF-8 BOM encoding when writing CSV files.
/// </summary>
public static class CsvFormatting
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '\t', '\r'];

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

        var safe = NeedsFormulaNeutralization(value) ? "'" + value : value;
        if (safe.IndexOfAny([',', '"', '\r', '\n']) < 0)
            return safe;

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>
    /// Encodes CSV content as UTF-8 with exactly one leading BOM, so Excel recognizes
    /// Unicode text such as Indian currency symbols and account names.
    /// </summary>
    public static byte[] EncodeCsvFile(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var payload = Utf8NoBom.GetBytes(content.TrimStart('\uFEFF'));
        var bytes = new byte[Utf8Bom.Length + payload.Length];
        Utf8Bom.CopyTo(bytes, 0);
        payload.CopyTo(bytes, Utf8Bom.Length);
        return bytes;
    }

    private static bool NeedsFormulaNeutralization(string value)
    {
        if (Array.IndexOf(FormulaPrefixes, value[0]) >= 0)
            return true;

        // Some spreadsheet importers trim leading whitespace before deciding whether a
        // cell is a formula, so inspect the first non-whitespace character as well.
        var index = 0;
        while (index < value.Length && char.IsWhiteSpace(value[index]))
            index++;

        return index < value.Length && Array.IndexOf(FormulaPrefixes, value[index]) >= 0;
    }
}
