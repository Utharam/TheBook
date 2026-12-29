namespace TheBook.Reports;

/// <summary>One calendar month of revenue, expenses and net for the dashboard trend.</summary>
public sealed record DashboardMonth(
    DateOnly MonthStart,
    string Label,
    long RevenueMinor,
    long ExpensesMinor,
    long NetMinor);

/// <summary>
/// One leaf ledger among the largest by absolute closing balance.
/// <see cref="ClosingMinor"/> is signed: positive is a credit balance, negative a debit balance.
/// </summary>
public sealed record DashboardTopLedger(
    Guid AccountId,
    string Code,
    string Name,
    TheBook.Core.AccountType Type,
    long ClosingMinor);

/// <summary>
/// Totals-based ratios for the dashboard snapshot. A ratio is null when its
/// denominator is zero, so the UI can show "Not available" instead of a bogus number.
/// </summary>
public sealed record DashboardRatios(
    decimal? NetProfitPercent,
    decimal? DebtToEquity,
    decimal? ReturnOnEquityPercent);

/// <summary>
/// One foreign currency's net activity on the dashboard: signed foreign major
/// units (negative = debit, positive = credit), the equivalent signed base
/// amount, and how many posted lines carried it.
/// </summary>
public sealed record DashboardForexCurrency(
    string Code,
    string Name,
    int DecimalPlaces,
    decimal ForeignNet,
    long BaseNetMinor,
    int LineCount);

/// <summary>
/// A UI-free snapshot of one book as of a date: balance-sheet and fiscal-year-to-date
/// profit-and-loss totals, a six-month trend, the largest leaf ledgers, the most
/// recent vouchers, simple totals-based ratios, and foreign-currency activity.
/// </summary>
public sealed record DashboardSnapshot(
    DateOnly AsOf,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    BalanceSheetTotals BalanceSheet,
    ProfitAndLossTotals ProfitAndLoss,
    IReadOnlyList<DashboardMonth> MonthlyTrend,
    IReadOnlyList<DashboardTopLedger> TopLedgers,
    IReadOnlyList<DaybookEntry> RecentVouchers,
    DashboardRatios Ratios,
    bool HasEntries,
    IReadOnlyList<DashboardForexCurrency>? ForexCurrencies = null);
