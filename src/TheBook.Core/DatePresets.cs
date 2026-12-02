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
