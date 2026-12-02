using TheBook.Core;

namespace TheBook.Core.Tests;

public class FiscalYearTests
{
    [Theory]
    [InlineData(2026, 3, 15, 4, 2025)]
    [InlineData(2026, 4, 1, 4, 2026)]
    [InlineData(2026, 1, 1, 1, 2026)]
    public void Fiscal_year_label_uses_start_month(int y, int m, int d, int start, int expected)
        => Assert.Equal(expected, FiscalYear.Label(new DateOnly(y, m, d), start));

    [Fact]
    public void Fiscal_year_range_ends_day_before_start_month()
    {
        var range = FiscalYear.Range(new DateOnly(2026, 3, 15), 4);

        Assert.Equal(new DateOnly(2025, 4, 1), range.Start);
        Assert.Equal(new DateOnly(2026, 3, 31), range.End);
    }

    [Fact]
    public void Fiscal_year_range_with_calendar_year_start()
    {
        var range = FiscalYear.Range(new DateOnly(2026, 6, 15), 1);

        Assert.Equal(new DateOnly(2026, 1, 1), range.Start);
        Assert.Equal(new DateOnly(2026, 12, 31), range.End);
    }
}
