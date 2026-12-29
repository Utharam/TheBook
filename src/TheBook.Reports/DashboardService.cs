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
        var forex = await BuildForexAsync(session, asOf, ct);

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
            HasEntries: recent.Count > 0,
            ForexCurrencies: forex);
    }

    /// <summary>
    /// Groups posted foreign-currency lines by currency for the dashboard Forex
    /// section. Public so the dashboard can refresh just this strip when the
    /// user returns from posting an FX entry without rebuilding every report.
    /// </summary>
    public static async Task<IReadOnlyList<DashboardForexCurrency>> BuildForexAsync(
        BookSession session,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var totals = new Dictionary<string, (decimal Foreign, long Base, int Count)>(StringComparer.OrdinalIgnoreCase);
        await using (var command = session.Connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT l.currency_code, l.amount_minor, l.fx_amount_minor, l.fx_scale
                FROM voucher_lines l
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE v.date <= @asOf
                  AND l.currency_code IS NOT NULL
                  AND LENGTH(TRIM(l.currency_code)) = 3
                  AND UPPER(l.currency_code) <> UPPER(@baseCurrency)
                  AND l.fx_amount_minor IS NOT NULL
                  AND l.fx_scale IS NOT NULL
                ORDER BY l.currency_code;
                """;
            command.Parameters.AddWithValue(
                "@asOf", asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@baseCurrency", session.Settings.Currency);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1) ||
                    reader.IsDBNull(2) || reader.IsDBNull(3))
                {
                    continue;
                }

                var code = reader.GetString(0).Trim().ToUpperInvariant();
                var scale = reader.GetInt64(3);
                if (code.Length != 3 || scale is < 0 or > 4)
                {
                    continue;
                }

                var factor = Money.ScaleFactor((int)scale);
                var foreign = (decimal)reader.GetInt64(2) / factor;
                var current = totals.GetValueOrDefault(code);
                totals[code] = (
                    current.Foreign + foreign,
                    checked(current.Base + reader.GetInt64(1)),
                    current.Count + 1);
            }
        }

        if (totals.Count == 0)
        {
            return [];
        }

        var currencies = await new CurrencyRepository(session).GetCurrenciesAsync(
            includeDisabled: true, cancellationToken: ct);
        var byCode = currencies.ToDictionary(currency => currency.Code, StringComparer.OrdinalIgnoreCase);

        return totals
            .Select(pair =>
            {
                var info = byCode.GetValueOrDefault(pair.Key);
                return new DashboardForexCurrency(
                    pair.Key.ToUpperInvariant(),
                    info?.Name ?? CurrencyCatalog.DefaultName(pair.Key),
                    info?.DecimalPlaces ?? CurrencyCatalog.DefaultDecimalPlaces(pair.Key),
                    pair.Value.Foreign,
                    pair.Value.Base,
                    pair.Value.Count);
            })
            .OrderByDescending(row => Math.Abs(row.BaseNetMinor))
            .ThenBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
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
