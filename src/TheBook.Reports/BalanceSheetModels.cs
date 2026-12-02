using TheBook.Core;

namespace TheBook.Reports;

public enum BalanceSheetSection
{
    Assets,
    Liabilities,
    Equity,
}

/// <summary>
/// One balance-sheet display row. Section headings are level 0 group rows; account rows keep
/// their trial-balance hierarchy below them. Retained-earnings rows are synthetic (display
/// only) and are never posted to the ledger.
/// </summary>
public sealed record BalanceSheetRow(
    BalanceSheetSection Section,
    Guid AccountId,
    Guid? ParentId,
    string Code,
    string Name,
    AccountType Type,
    bool IsGroup,
    int Level,
    long AmountMinor,
    bool IsSynthetic);

/// <summary>
/// Balance-sheet totals. Assets is the natural debit total; liabilities and equity are
/// natural credit totals. Equity includes the synthetic prior and current earnings rows.
/// </summary>
public sealed record BalanceSheetTotals(
    long AssetsMinor,
    long LiabilitiesMinor,
    long EquityMinor,
    bool IsBalanced);

public sealed record BalanceSheetReport(
    IReadOnlyList<BalanceSheetRow> Rows,
    BalanceSheetTotals Totals);
