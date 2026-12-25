using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// Parses short keyboard dates such as <c>1-4</c>, <c>15/4/20</c>, or
/// <c>2020-04-15</c>, plus <c>t</c> for today and <c>+</c>/<c>-</c> to step
/// relative to a reference date. Used by the typeable date box in place of
/// the three-drum WinUI picker.
/// </summary>
public static class DateInput
{
    public static bool TryParse(
        string? input,
        DateOnly today,
        DateOnly reference,
        out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        if (text.Equals("t", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("today", StringComparison.OrdinalIgnoreCase))
        {
            date = today;
            return true;
        }

        if (text is "+" or "-")
        {
            date = reference.AddDays(text == "+" ? 1 : -1);
            return true;
        }

        if (text.Length > 1 && (text[0] == '+' || text[0] == '-') &&
            int.TryParse(text[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var delta))
        {
            try
            {
                date = reference.AddDays(text[0] == '+' ? delta : -delta);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        // Compact ISO: yyyyMMdd.
        if (text.Length == 8 && text.All(char.IsAsciiDigit))
        {
            return TryBuild(
                int.Parse(text[..4], CultureInfo.InvariantCulture),
                int.Parse(text.Substring(4, 2), CultureInfo.InvariantCulture),
                int.Parse(text.Substring(6, 2), CultureInfo.InvariantCulture),
                out date);
        }

        var parts = text.Split(['-', '/', '.'], StringSplitOptions.TrimEntries);
        if (parts.Length == 3 && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit)))
        {
            int year;
            int month;
            int day;
            if (parts[0].Length == 4)
            {
                year = int.Parse(parts[0], CultureInfo.InvariantCulture);
                month = int.Parse(parts[1], CultureInfo.InvariantCulture);
                day = int.Parse(parts[2], CultureInfo.InvariantCulture);
            }
            else if (parts[2].Length == 4)
            {
                day = int.Parse(parts[0], CultureInfo.InvariantCulture);
                month = int.Parse(parts[1], CultureInfo.InvariantCulture);
                year = int.Parse(parts[2], CultureInfo.InvariantCulture);
            }
            else
            {
                day = int.Parse(parts[0], CultureInfo.InvariantCulture);
                month = int.Parse(parts[1], CultureInfo.InvariantCulture);
                var shortYear = int.Parse(parts[2], CultureInfo.InvariantCulture);
                year = shortYear >= 70 ? 1900 + shortYear : 2000 + shortYear;
            }

            return TryBuild(year, month, day, out date);
        }

        if (parts.Length == 2 && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit)))
        {
            // Indian day-month shorthand: use the reference year.
            return TryBuild(
                reference.Year,
                int.Parse(parts[1], CultureInfo.InvariantCulture),
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                out date);
        }

        if (text.Length <= 2 && text.All(char.IsAsciiDigit))
        {
            return TryBuild(
                reference.Year,
                reference.Month,
                int.Parse(text, CultureInfo.InvariantCulture),
                out date);
        }

        // Named months such as "25 Dec 2026" or "31 Mar".
        var parsed = TryNamed(text, reference.Year, out date);
        return parsed;
    }

    private static bool TryNamed(string text, int fallbackYear, out DateOnly date)
    {
        string[] withYearFormats =
        [
            "d MMM yyyy", "dd MMM yyyy", "d MMMM yyyy", "dd MMMM yyyy",
            "d MMM yy", "dd MMM yy", "d MMMM yy", "dd MMMM yy",
        ];

        if (DateOnly.TryParseExact(text, withYearFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return true;
        }

        // Month-name forms without a year default to the reference year.
        if (DateOnly.TryParseExact(
                text + " " + fallbackYear.ToString(CultureInfo.InvariantCulture),
                withYearFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date))
        {
            return true;
        }

        date = default;
        return false;
    }

    private static bool TryBuild(int year, int month, int day, out DateOnly date)
    {
        if (year is < 1900 or > 2200 || month is < 1 or > 12 || day < 1 || day > 31)
        {
            date = default;
            return false;
        }

        try
        {
            date = new DateOnly(year, month, day);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            date = default;
            return false;
        }
    }
}
