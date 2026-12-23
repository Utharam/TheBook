namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// The masters read from a Tally XML export: groups, ledgers, and the base
/// currency settings. Tally names keep their raw exported text so callers can
/// match voucher ledger references exactly.
/// </summary>
public sealed record TallyMasterExport(
    string? CompanyName,
    IReadOnlyList<TallyGroupRecord> Groups,
    IReadOnlyList<TallyLedgerRecord> Ledgers,
    string? BaseCurrencyCode,
    int? BaseCurrencyDecimals);

/// <summary>
/// One Tally group master. The raw name is the NAME attribute as exported;
/// the parent and flags are trimmed.
/// </summary>
public sealed record TallyGroupRecord(
    string RawName, string? ParentName, bool IsRevenue, bool IsDeemedPositive, bool IsDeleted);

/// <summary>
/// One Tally ledger master. The raw name is the NAME attribute as exported;
/// the parent, opening balance text, and flags are trimmed.
/// </summary>
public sealed record TallyLedgerRecord(
    string RawName, string? ParentName, string? OpeningBalanceText, bool IsDeleted);

/// <summary>
/// The vouchers read from a Tally transactions XML export.
/// </summary>
public sealed record TallyVoucherExport(string? CompanyName, IReadOnlyList<TallyVoucherRecord> Vouchers);

/// <summary>
/// One Tally voucher with its scalar fields trimmed and its accounting ledger
/// lines collected from both direct and inventory allocation entries.
/// </summary>
public sealed record TallyVoucherRecord(
    string TypeName, string VoucherNumber, string? DateText, string? Narration, string? Reference,
    bool IsOptional, bool IsVoid, bool IsDeleted, bool IsCancelled, bool IsOpeningBalance,
    IReadOnlyList<TallyLedgerLineRecord> LedgerLines);

/// <summary>
/// One accounting line of a Tally voucher. The ledger name is kept raw so it
/// can be matched against the raw master name; the amount text is trimmed.
/// </summary>
public sealed record TallyLedgerLineRecord(string LedgerName, string? AmountText);
