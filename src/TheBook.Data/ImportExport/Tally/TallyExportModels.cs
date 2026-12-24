using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>How a Book account is represented in the Tally export.</summary>
public enum TallyMappingKind
{
    StandardGroup,
    CustomGroup,
    Ledger,
}

/// <summary>
/// One mapping row shown in the export preview. Standard groups use Tally's
/// canonical name; custom groups and ledgers use the trimmed Book name.
/// </summary>
public sealed record TallyAccountMapping(
    string AccountCode,
    string BookName,
    bool IsGroup,
    TallyMappingKind Kind,
    string TallyName,
    string? TallyParent);

/// <summary>A custom Tally group to create, with its mapped parent group name.</summary>
public sealed record TallyExportGroup(string Name, string ParentName);

/// <summary>
/// A ledger to create. OpeningMinor is the signed sum of voucher lines dated
/// before the books start date (negative debit, positive credit).
/// </summary>
public sealed record TallyExportLedger(
    string AccountCode,
    string Name,
    string ParentGroupName,
    long OpeningMinor);

/// <summary>A voucher line with signed minor units: negative debit, positive credit.</summary>
public sealed record TallyExportLine(string LedgerName, long AmountMinor);

/// <summary>An accounting voucher to write to Transactions.xml.</summary>
public sealed record TallyExportVoucher(
    VoucherType Type,
    string Number,
    DateOnly Date,
    string? Narration,
    string? Reference,
    IReadOnlyList<TallyExportLine> Lines);

/// <summary>Counts and opening balance totals for the export preview.</summary>
public sealed record TallyExportSummary(
    int CustomGroupCount,
    int StandardGroupCount,
    int LedgerCount,
    int OpeningLedgerCount,
    long OpeningDebitMinor,
    long OpeningCreditMinor,
    IReadOnlyList<TallyVoucherCount> VoucherCounts);

/// <summary>
/// The complete, validated dry-run of a Tally XML export. Nothing is written
/// here; the writer refuses plans whose <see cref="HasErrors"/> is true.
/// </summary>
public sealed record TallyExportPlan(
    string BookName,
    string Currency,
    int DecimalPlaces,
    DateOnly BooksStartDate,
    int FiscalYearStartMonth,
    IReadOnlyList<TallyAccountMapping> Mappings,
    IReadOnlyList<TallyExportGroup> CustomGroups,
    IReadOnlyList<TallyExportLedger> Ledgers,
    IReadOnlyList<TallyExportVoucher> Vouchers,
    TallyExportSummary Summary,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Errors)
{
    public bool HasErrors => Errors.Count > 0;
}

/// <summary>The full paths of the two XML files written by the Tally export.</summary>
public sealed record TallyExportFileResult(string MastersPath, string TransactionsPath);
