using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// The date-window presets shared by the report screens. A preset resolves to an
/// inclusive window; only <see cref="DatePreset.Custom"/> takes the caller's dates.
/// </summary>
public enum DatePreset
{
    Today,
    ThisWeek,
    ThisMonth,
    ThisFiscalYear,
    AllTime,
    Custom,
}

/// <summary>
/// Resolves report date windows from presets. Weeks run Monday through Sunday;
/// fiscal years use the book's fiscal-year start month.
/// </summary>
public static class DatePresets
{
    public static (DateOnly Start, DateOnly End) Resolve(
        DatePreset preset,
        DateOnly today,
        int fiscalYearStartMonth,
        DateOnly customStart = default,
        DateOnly customEnd = default)
    {
        return preset switch
        {
            DatePreset.Today => (today, today),
            DatePreset.ThisWeek => Week(today),
            DatePreset.ThisMonth => Month(today),
            DatePreset.ThisFiscalYear => FiscalYear.Range(today, fiscalYearStartMonth),
            DatePreset.AllTime => (DateOnly.MinValue, DateOnly.MaxValue),
            DatePreset.Custom => (customStart, customEnd),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown date preset."),
        };
    }

    /// <summary>
    /// Formats a resolved window for people. Open-ended sentinel windows (such as
    /// All Time) read as plain words instead of year-0001 / year-9999 dates.
    /// </summary>
    public static string FormatWindow(DateOnly start, DateOnly end)
    {
        if (start == DateOnly.MinValue && end == DateOnly.MaxValue)
        {
            return "all dates";
        }

        if (start == DateOnly.MinValue)
        {
            return $"through {FormatDay(end)}";
        }

        if (end == DateOnly.MaxValue)
        {
            return $"from {FormatDay(start)}";
        }

        return $"{FormatDay(start)} to {FormatDay(end)}";
    }

    private static string FormatDay(DateOnly value) =>
        value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static (DateOnly Start, DateOnly End) Week(DateOnly today)
    {
        var offset = ((int)today.DayOfWeek + 6) % 7;
        var start = today.AddDays(-offset);
        return (start, start.AddDays(6));
    }

    private static (DateOnly Start, DateOnly End) Month(DateOnly today) => (
        new DateOnly(today.Year, today.Month, 1),
        new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month)));
}
