using TheBook.Core;

namespace TheBook.Core.Tests;

public class DatePresetsTests
{
    [Fact]
    public void Today_resolves_to_the_single_day()
    {
        var today = new DateOnly(2026, 12, 2);

        var (start, end) = DatePresets.Resolve(DatePreset.Today, today, fiscalYearStartMonth: 1);

        Assert.Equal(today, start);
        Assert.Equal(today, end);
    }

    [Fact]
    public void This_week_is_monday_through_sunday_across_a_month_boundary()
    {
        // 2026-11-28 is a Saturday; the week runs Mon 2026-11-23 .. Sun 2026-11-29.
        var (start, end) = DatePresets.Resolve(
            DatePreset.ThisWeek, new DateOnly(2026, 11, 28), fiscalYearStartMonth: 1);

        Assert.Equal(new DateOnly(2026, 11, 23), start);
        Assert.Equal(new DateOnly(2026, 11, 29), end);
    }

    [Fact]
    public void This_week_on_a_monday_starts_on_the_same_day()
    {
        var (start, end) = DatePresets.Resolve(
            DatePreset.ThisWeek, new DateOnly(2026, 11, 30), fiscalYearStartMonth: 1);

        Assert.Equal(new DateOnly(2026, 11, 30), start);
        Assert.Equal(new DateOnly(2026, 12, 6), end);
    }

    [Fact]
    public void This_month_is_the_first_to_the_last_day_of_the_month()
    {
        var (start, end) = DatePresets.Resolve(
            DatePreset.ThisMonth, new DateOnly(2026, 2, 14), fiscalYearStartMonth: 1);

        Assert.Equal(new DateOnly(2026, 2, 1), start);
        Assert.Equal(new DateOnly(2026, 2, 28), end);
    }

    [Fact]
    public void This_fiscal_year_uses_the_book_fiscal_year_start_month()
    {
        // A book whose fiscal year starts in April: December 2026 belongs to FY 2026
        // (2026-04-01 .. 2027-03-31).
        var (start, end) = DatePresets.Resolve(
            DatePreset.ThisFiscalYear, new DateOnly(2026, 12, 2), fiscalYearStartMonth: 4);

        Assert.Equal(new DateOnly(2026, 4, 1), start);
        Assert.Equal(new DateOnly(2027, 3, 31), end);
    }

    [Fact]
    public void This_fiscal_year_wraps_for_a_date_before_the_start_month()
    {
        var (start, end) = DatePresets.Resolve(
            DatePreset.ThisFiscalYear, new DateOnly(2026, 2, 2), fiscalYearStartMonth: 4);

        Assert.Equal(new DateOnly(2025, 4, 1), start);
        Assert.Equal(new DateOnly(2026, 3, 31), end);
    }

    [Fact]
    public void All_time_spans_the_whole_date_range()
    {
        var (start, end) = DatePresets.Resolve(
            DatePreset.AllTime, new DateOnly(2026, 12, 2), fiscalYearStartMonth: 1);

        Assert.Equal(DateOnly.MinValue, start);
        Assert.Equal(DateOnly.MaxValue, end);
    }

    [Fact]
    public void Format_window_hides_the_sentinel_dates_for_all_time()
    {
        Assert.Equal("all dates", DatePresets.FormatWindow(DateOnly.MinValue, DateOnly.MaxValue));
    }

    [Fact]
    public void Format_window_reads_a_normal_range_as_iso_days()
    {
        Assert.Equal(
            "2020-04-01 to 2021-03-31",
            DatePresets.FormatWindow(new DateOnly(2020, 4, 1), new DateOnly(2021, 3, 31)));
    }

    [Fact]
    public void Format_window_describes_open_ended_ranges()
    {
        Assert.Equal("through 2021-03-31", DatePresets.FormatWindow(DateOnly.MinValue, new DateOnly(2021, 3, 31)));
        Assert.Equal("from 2020-04-01", DatePresets.FormatWindow(new DateOnly(2020, 4, 1), DateOnly.MaxValue));
    }

    [Fact]
    public void Custom_passes_the_given_window_through()
    {
        var (start, end) = DatePresets.Resolve(
            DatePreset.Custom,
            new DateOnly(2026, 12, 2),
            fiscalYearStartMonth: 1,
            customStart: new DateOnly(2026, 5, 1),
            customEnd: new DateOnly(2026, 5, 31));

        Assert.Equal(new DateOnly(2026, 5, 1), start);
        Assert.Equal(new DateOnly(2026, 5, 31), end);
    }

    [Fact]
    public void Step_today_moves_one_day_across_month_year_and_leap_boundaries()
    {
        Assert.Equal(
            (new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 1)),
            DatePresets.Step(
                DatePreset.Today,
                new DateOnly(2026, 12, 31),
                new DateOnly(2026, 12, 31),
                1,
                fiscalYearStartMonth: 1));

        Assert.Equal(
            (new DateOnly(2028, 2, 29), new DateOnly(2028, 2, 29)),
            DatePresets.Step(
                DatePreset.Today,
                new DateOnly(2028, 2, 28),
                new DateOnly(2028, 2, 28),
                1,
                fiscalYearStartMonth: 1));

        Assert.Equal(
            (new DateOnly(2028, 2, 29), new DateOnly(2028, 2, 29)),
            DatePresets.Step(
                DatePreset.Today,
                new DateOnly(2028, 3, 1),
                new DateOnly(2028, 3, 1),
                -1,
                fiscalYearStartMonth: 1));
    }

    [Fact]
    public void Step_this_week_moves_seven_days()
    {
        Assert.Equal(
            (new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29)),
            DatePresets.Step(
                DatePreset.ThisWeek,
                new DateOnly(2026, 11, 16),
                new DateOnly(2026, 11, 22),
                1,
                fiscalYearStartMonth: 1));

        Assert.Equal(
            (new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 8)),
            DatePresets.Step(
                DatePreset.ThisWeek,
                new DateOnly(2026, 11, 9),
                new DateOnly(2026, 11, 15),
                -1,
                fiscalYearStartMonth: 1));
    }

    [Fact]
    public void Step_this_month_keeps_whole_months_and_handles_month_end_and_leap_year()
    {
        Assert.Equal(
            (new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)),
            DatePresets.Step(DatePreset.ThisMonth, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), 1, 1));
        Assert.Equal(
            (new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)),
            DatePresets.Step(DatePreset.ThisMonth, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), 1, 1));
        Assert.Equal(
            (new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)),
            DatePresets.Step(DatePreset.ThisMonth, new DateOnly(2028, 1, 1), new DateOnly(2028, 1, 31), 1, 1));
        Assert.Equal(
            (new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)),
            DatePresets.Step(DatePreset.ThisMonth, new DateOnly(2028, 3, 1), new DateOnly(2028, 3, 31), -1, 1));
        Assert.Equal(new DateOnly(2026, 2, 28), DatePresets.ShiftMonths(new DateOnly(2026, 1, 31), 1));
        Assert.Equal(new DateOnly(2024, 2, 29), DatePresets.ShiftMonths(new DateOnly(2024, 1, 31), 1));
    }

    [Fact]
    public void Step_this_fiscal_year_moves_one_fiscal_year_for_the_book_start_month()
    {
        Assert.Equal(
            (new DateOnly(2027, 4, 1), new DateOnly(2028, 3, 31)),
            DatePresets.Step(
                DatePreset.ThisFiscalYear,
                new DateOnly(2026, 4, 1),
                new DateOnly(2027, 3, 31),
                1,
                4));
        Assert.Equal(
            (new DateOnly(2025, 4, 1), new DateOnly(2026, 3, 31)),
            DatePresets.Step(
                DatePreset.ThisFiscalYear,
                new DateOnly(2026, 4, 1),
                new DateOnly(2027, 3, 31),
                -1,
                4));

        // A March-start fiscal year ending in a leap February stays month-end.
        Assert.Equal(
            (new DateOnly(2023, 3, 1), new DateOnly(2024, 2, 29)),
            DatePresets.Step(
                DatePreset.ThisFiscalYear,
                new DateOnly(2024, 3, 1),
                new DateOnly(2025, 2, 28),
                -1,
                3));
    }

    [Fact]
    public void Step_custom_shifts_by_the_inclusive_window_length()
    {
        Assert.Equal(
            (new DateOnly(2026, 4, 11), new DateOnly(2026, 4, 20)),
            DatePresets.Step(
                DatePreset.Custom,
                new DateOnly(2026, 4, 1),
                new DateOnly(2026, 4, 10),
                1,
                1));
        Assert.Equal(
            (new DateOnly(2026, 3, 22), new DateOnly(2026, 3, 31)),
            DatePresets.Step(
                DatePreset.Custom,
                new DateOnly(2026, 4, 1),
                new DateOnly(2026, 4, 10),
                -1,
                1));
        Assert.Equal(
            (new DateOnly(2026, 6, 1), new DateOnly(2026, 7, 1)),
            DatePresets.Step(
                DatePreset.Custom,
                new DateOnly(2026, 5, 1),
                new DateOnly(2026, 5, 31),
                1,
                1));
    }

    [Fact]
    public void Step_all_time_and_zero_delta_are_no_ops()
    {
        Assert.Equal(
            (DateOnly.MinValue, DateOnly.MaxValue),
            DatePresets.Step(
                DatePreset.AllTime,
                DateOnly.MinValue,
                DateOnly.MaxValue,
                1,
                1));
        Assert.Equal(
            (new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)),
            DatePresets.Step(
                DatePreset.ThisMonth,
                new DateOnly(2026, 4, 1),
                new DateOnly(2026, 4, 30),
                0,
                1));
    }

    [Fact]
    public void Quick_balance_sheet_presets_resolve_month_and_fiscal_year_ends()
    {
        Assert.Equal(
            new DateOnly(2026, 11, 30),
            DatePresets.EndOfPreviousMonth(new DateOnly(2026, 12, 29)));
        Assert.Equal(
            new DateOnly(2028, 2, 29),
            DatePresets.EndOfPreviousMonth(new DateOnly(2028, 3, 15)));
        Assert.Equal(
            new DateOnly(2026, 3, 31),
            DatePresets.EndOfPreviousFiscalYear(new DateOnly(2026, 12, 29), fiscalYearStartMonth: 4));
        Assert.Equal(
            new DateOnly(2025, 12, 31),
            DatePresets.EndOfPreviousFiscalYear(new DateOnly(2026, 12, 29), fiscalYearStartMonth: 1));
    }
}
