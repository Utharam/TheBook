namespace TheBook.Core;

public static class FiscalYear
{
    public static int Label(DateOnly date, int startMonth)
        => date.Month < startMonth ? date.Year - 1 : date.Year;

    public static (DateOnly Start, DateOnly End) Range(DateOnly date, int startMonth)
    {
        var start = new DateOnly(Label(date, startMonth), startMonth, 1);
        return (start, start.AddYears(1).AddDays(-1));
    }
}
