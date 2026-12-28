using System.Globalization;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Builds a <see cref="DashboardSnapshot"/> from a book session. The balance sheet
/// is as of the requested date; profit and loss covers the fiscal year to date;
/// the trend covers the six calendar months ending with the as-of month.
/// Read-only and deterministic for a given book state and as-of date.
/// </summary>
public sealed class DashboardService
{
    public async Task<DashboardSnapshot> BuildAsync(
        BookSession session,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var periodStart = asOf == DateOnly.MinValue
            ? DateOnly.MinValue
            : FiscalYear.Range(asOf, session.Settings.FiscalYearStartMonth).Start;

        var balanceSheet = await new BalanceSheetService().BuildAsync(session, asOf, ct);
        var profitAndLoss = await new ProfitAndLossService().BuildAsync(session, periodStart, asOf, ct);
        var monthlyTrend = await BuildMonthlyTrendAsync(session, asOf, ct);
        var topLedgers = await BuildTopLedgersAsync(session, asOf, ct);
        var recent = await new DaybookService().GetRecentAsync(session, 5, ct);

        var totals = profitAndLoss.Totals;
        var ratios = new DashboardRatios(
            NetProfitPercent: totals.RevenueMinor <= 0
                ? null
                : (decimal)totals.NetProfitMinor / totals.RevenueMinor * 100m,
            DebtToEquity: balanceSheet.Totals.EquityMinor <= 0
                ? null
                : (decimal)balanceSheet.Totals.LiabilitiesMinor / balanceSheet.Totals.EquityMinor,
            ReturnOnEquityPercent: balanceSheet.Totals.EquityMinor <= 0
                ? null
                : (decimal)totals.NetProfitMinor / balanceSheet.Totals.EquityMinor * 100m);

        return new DashboardSnapshot(
            asOf,
            periodStart,
            asOf,
            balanceSheet.Totals,
            totals,
            monthlyTrend,
            topLedgers,
            recent,
            ratios,
            HasEntries: recent.Count > 0);
    }

    private static async Task<IReadOnlyList<DashboardMonth>> BuildMonthlyTrendAsync(
        BookSession session,
        DateOnly asOf,
        CancellationToken ct)
    {
        var months = new List<DashboardMonth>(6);
        foreach (var monthStart in MonthStarts(asOf))
        {
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);
            if (monthEnd > asOf)
            {
                monthEnd = asOf;
            }

            long revenue = 0;
            long expenses = 0;
            if (monthStart <= monthEnd)
            {
                var report = await new ProfitAndLossService().BuildAsync(
                    session, monthStart, monthEnd, ct);
                revenue = report.Totals.RevenueMinor;
                expenses = report.Totals.ExpensesMinor;
            }

            months.Add(new DashboardMonth(
                monthStart,
                monthStart.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                revenue,
                expenses,
                revenue - expenses));
        }

        return months;
    }

    private static async Task<IReadOnlyList<DashboardTopLedger>> BuildTopLedgersAsync(
        BookSession session,
        DateOnly asOf,
        CancellationToken ct)
    {
        var trialBalance = await new TrialBalanceService().BuildAsync(
            session, DateOnly.MinValue, asOf, ct);

        return trialBalance.Rows
            .Where(row => !row.IsGroup && row.ClosingMinor != 0)
            .OrderByDescending(row => Math.Abs(row.ClosingMinor))
            .ThenBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .Select(row => new DashboardTopLedger(
                row.AccountId, row.Code, row.Name, row.Type, row.ClosingMinor))
            .ToList();
    }

    /// <summary>The first day of each of the six months ending with the as-of month.</summary>
    private static IEnumerable<DateOnly> MonthStarts(DateOnly asOf)
    {
        // Absolute month index with year 1 month 1 as zero, clamped at the
        // calendar minimum so an early as-of date still yields six months.
        var current = (asOf.Year - 1) * 12 + (asOf.Month - 1);
        var start = Math.Max(0, current - 5);
        for (var i = 0; i < 6; i++)
        {
            var index = start + i;
            yield return new DateOnly(1 + index / 12, 1 + index % 12, 1);
        }
    }
}
