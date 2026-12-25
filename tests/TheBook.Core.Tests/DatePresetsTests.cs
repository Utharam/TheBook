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
}
