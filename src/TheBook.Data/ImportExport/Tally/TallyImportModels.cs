using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Book settings used for a Tally import, prefilled from the export and
/// editable in the review dialog before the plan is built.
/// </summary>
public sealed record TallyImportOptions(
    string BookName, string Currency, int DecimalPlaces, int FiscalYearStartMonth, DateOnly BooksStartDate);

/// <summary>
/// One planned chart-of-accounts entry. Group codes are G001..., ledger codes
/// are L001..., and ParentCode points at the parent group's code.
/// </summary>
public sealed record TallyPlannedAccount(
    string Code, string Name, AccountType Type, bool IsGroup, string? ParentCode);

/// <summary>
/// One opening balance line: AmountMinor is a positive magnitude and Side
/// carries the direction.
/// </summary>
public sealed record TallyPlannedOpeningLine(string AccountCode, DebitCredit Side, long AmountMinor);

/// <summary>
/// One voucher line with the signed amount: negative is a debit, positive is a credit.
/// </summary>
public sealed record TallyPlannedVoucherLine(string AccountCode, long AmountMinor);

public sealed record TallyPlannedVoucher(
    VoucherType Type, DateOnly Date, string? Narration, string? Reference,
    IReadOnlyList<TallyPlannedVoucherLine> Lines);

public sealed record TallyVoucherCount(VoucherType Type, int Count);

public sealed record TallySkippedVoucherCount(string TallyType, string Reason, int Count);

/// <summary>
/// Counts and notes for the review dialog. GroupCount and LedgerCount are the
/// final planned counts, including the injected opening difference accounts
/// when they are present. OpeningDifferenceMinor is the absolute magnitude and
/// OpeningDifferenceSide is the balancing line's side.
/// </summary>
public sealed record TallyImportSummary(
    int GroupCount, int LedgerCount, int OpeningLineCount,
    long OpeningDifferenceMinor, DebitCredit? OpeningDifferenceSide,
    IReadOnlyList<TallyVoucherCount> ImportedVouchers,
    IReadOnlyList<TallySkippedVoucherCount> SkippedVouchers,
    IReadOnlyList<string> Notes);

/// <summary>
/// The complete, validated dry-run of a Tally XML import. Nothing is written
/// here; Task 3 persists the plan only when <see cref="HasErrors"/> is false.
/// </summary>
public sealed record TallyImportPlan(
    TallyImportOptions Options, string? TallyCompanyName,
    IReadOnlyList<TallyPlannedAccount> Accounts,
    IReadOnlyList<TallyPlannedOpeningLine> OpeningLines,
    IReadOnlyList<TallyPlannedVoucher> Vouchers,
    TallyImportSummary Summary, IReadOnlyList<string> Errors)
{
    public bool HasErrors => Errors.Count > 0;
}

/// <summary>
/// The outcome of persisting a <see cref="TallyImportPlan"/>: either every
/// account and voucher was written or the book was left unchanged.
/// </summary>
public sealed record TallyImportResult(
    bool Success, int AccountsImported, int VouchersImported, IReadOnlyList<string> Errors)
{
    public static TallyImportResult Ok(int accounts, int vouchers) =>
        new(true, accounts, vouchers, []);

    public static TallyImportResult Fail(IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return new(false, 0, 0, errors);
    }
}
