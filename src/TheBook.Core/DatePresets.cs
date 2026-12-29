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

    /// <summary>
    /// Steps a resolved report window by <paramref name="delta"/> preset-sized
    /// units: Today moves one day, This Week seven days, This Month one calendar
    /// month (month-end dates clamp to the target month's last day), This Fiscal
    /// Year one fiscal year, and Custom one full window length (inclusive) so a
    /// stepped custom window keeps its size. All Time is a no-op. The caller
    /// transitions stepped presets to Custom when persisting.
    /// </summary>
    public static (DateOnly Start, DateOnly End) Step(
        DatePreset preset,
        DateOnly start,
        DateOnly end,
        int delta,
        int fiscalYearStartMonth)
    {
        if (delta == 0 || preset == DatePreset.AllTime)
        {
            return (start, end);
        }

        return preset switch
        {
            DatePreset.Today => (
                AddDaysClamped(start, delta),
                AddDaysClamped(end, delta)),
            DatePreset.ThisWeek => (
                AddDaysClamped(start, 7L * delta),
                AddDaysClamped(end, 7L * delta)),
            DatePreset.ThisMonth => StepMonthWindow(start, end, delta),
            DatePreset.ThisFiscalYear => StepFiscalYear(start, delta, fiscalYearStartMonth),
            DatePreset.Custom => StepCustomWindow(start, end, delta),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown date preset."),
        };
    }

    /// <summary>
    /// Shifts a single date by calendar months, clamping the day to the target
    /// month's last day (31 January +1 month = 28 or 29 February). Balance-sheet
    /// as-of stepping uses this helper.
    /// </summary>
    public static DateOnly ShiftMonths(DateOnly value, int months)
    {
        if (months == 0)
        {
            return value;
        }

        var totalMonths = (long)(value.Year - 1) * 12 + (value.Month - 1) + months;
        var maxMonth = 9999L * 12 - 1;
        totalMonths = Math.Clamp(totalMonths, 0, maxMonth);
        var year = (int)(totalMonths / 12) + 1;
        var month = (int)(totalMonths % 12) + 1;
        var day = Math.Min(value.Day, DateTime.DaysInMonth(year, month));
        return new DateOnly(year, month, day);
    }

    /// <summary>The last day of the calendar month before <paramref name="today"/>.</summary>
    public static DateOnly EndOfPreviousMonth(DateOnly today)
    {
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);
        return AddDaysClamped(firstOfMonth, -1);
    }

    /// <summary>
    /// The last day of the fiscal year before the one containing <paramref name="today"/>,
    /// using the book's fiscal-year start month.
    /// </summary>
    public static DateOnly EndOfPreviousFiscalYear(DateOnly today, int fiscalYearStartMonth)
    {
        var (start, _) = FiscalYear.Range(today, fiscalYearStartMonth);
        return AddDaysClamped(start, -1);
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

    private static (DateOnly Start, DateOnly End) StepMonthWindow(
        DateOnly start,
        DateOnly end,
        int delta)
    {
        // Resolved This Month windows are whole calendar months: keep them whole
        // when stepping across unequal month lengths (February -> March, etc.).
        var startMonthEnd = new DateOnly(
            start.Year,
            start.Month,
            DateTime.DaysInMonth(start.Year, start.Month));
        if (start.Day == 1 && end == startMonthEnd)
        {
            var shiftedStart = ShiftMonths(start, delta);
            var shiftedEnd = new DateOnly(
                shiftedStart.Year,
                shiftedStart.Month,
                DateTime.DaysInMonth(shiftedStart.Year, shiftedStart.Month));
            return (shiftedStart, shiftedEnd);
        }

        return (ShiftMonths(start, delta), ShiftMonths(end, delta));
    }

    private static (DateOnly Start, DateOnly End) StepFiscalYear(
        DateOnly start,
        int delta,
        int fiscalYearStartMonth)
    {
        var shiftedStart = AddYearsClamped(start, delta);
        return FiscalYear.Range(shiftedStart, fiscalYearStartMonth);
    }

    private static (DateOnly Start, DateOnly End) StepCustomWindow(
        DateOnly start,
        DateOnly end,
        int delta)
    {
        if (end < start)
        {
            return (start, end);
        }

        var length = (long)end.DayNumber - start.DayNumber + 1;
        var shift = length * delta;
        return (AddDaysClamped(start, shift), AddDaysClamped(end, shift));
    }

    private static DateOnly AddDaysClamped(DateOnly value, long days)
    {
        var dayNumber = (long)value.DayNumber + days;
        if (dayNumber <= DateOnly.MinValue.DayNumber)
        {
            return DateOnly.MinValue;
        }

        if (dayNumber >= DateOnly.MaxValue.DayNumber)
        {
            return DateOnly.MaxValue;
        }

        return DateOnly.FromDayNumber((int)dayNumber);
    }

    private static DateOnly AddYearsClamped(DateOnly value, int years)
    {
        var year = (long)value.Year + years;
        if (year < 1)
        {
            return DateOnly.MinValue;
        }

        if (year > 9999)
        {
            return DateOnly.MaxValue;
        }

        var targetYear = (int)year;
        var day = Math.Min(value.Day, DateTime.DaysInMonth(targetYear, value.Month));
        return new DateOnly(targetYear, value.Month, day);
    }
}
