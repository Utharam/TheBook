using TheBook.Core;

namespace TheBook.Reports;

/// <summary>
/// One trial balance line. Amounts are signed minor units: positive is a credit balance,
/// negative is a debit balance. Debit/Credit period columns are positive magnitudes.
/// </summary>
public sealed record TrialBalanceRow(
    Guid AccountId,
    Guid? ParentId,
    string Code,
    string Name,
    AccountType Type,
    bool IsGroup,
    int Level,
    long OpeningMinor,
    long DebitMinor,
    long CreditMinor,
    long ClosingMinor);

/// <summary>
/// Report totals split by side. The three pairs must each balance for <see cref="IsBalanced"/>
/// to be true.
/// </summary>
public sealed record TrialBalanceTotals(
    long OpeningDebitMinor,
    long OpeningCreditMinor,
    long DebitMinor,
    long CreditMinor,
    long ClosingDebitMinor,
    long ClosingCreditMinor,
    bool IsBalanced);

public sealed record TrialBalanceReport(
    IReadOnlyList<TrialBalanceRow> Rows,
    TrialBalanceTotals Totals);
