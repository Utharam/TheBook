using TheBook.Core;

namespace TheBook.Reports;

/// <summary>
/// One profit-and-loss line. Amounts are natural positive: revenue is credit minus debit,
/// expense is debit minus credit, so contra activity can make a line negative.
/// </summary>
public sealed record ProfitAndLossRow(
    Guid AccountId,
    Guid? ParentId,
    string Code,
    string Name,
    AccountType Type,
    bool IsGroup,
    int Level,
    long AmountMinor);

/// <summary>
/// Profit-and-loss totals. Revenue and expenses are summed from leaf rows only, so group
/// rollups are never counted twice; a loss produces a negative net profit.
/// </summary>
public sealed record ProfitAndLossTotals(
    long RevenueMinor,
    long ExpensesMinor,
    long NetProfitMinor);

public sealed record ProfitAndLossReport(
    IReadOnlyList<ProfitAndLossRow> Rows,
    ProfitAndLossTotals Totals);
