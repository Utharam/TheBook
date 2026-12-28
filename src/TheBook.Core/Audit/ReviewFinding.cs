namespace TheBook.Core.Audit;

/// <summary>
/// The kind of a <see cref="ReviewFinding"/>. Declaration order is the deterministic
/// sort order used for findings of the same account.
/// </summary>
public enum ReviewFindingKind
{
    DormantAccount,
    RecurringStopped,
    SuddenPatternChange
}

/// <summary>
/// One prompt produced by <see cref="ReviewScan"/>. Findings are prompts only:
/// recording an attestation or dismissing the finding never posts to the ledger.
/// Supporting fields are populated per <see cref="Kind"/>:
/// <list type="bullet">
/// <item>DormantAccount: <see cref="RelevantDate"/> and <see cref="LastActivityDate"/> are the
/// last posting date, and <see cref="DaysSinceLastActivity"/> is set.</item>
/// <item>RecurringStopped: <see cref="RelevantDate"/> is the first day of the missing
/// expected month, <see cref="LastActivityDate"/> is the last posting date, and
/// <see cref="MonthlyOccurrenceCount"/> is the active-month count in the lookback window.</item>
/// <item>SuddenPatternChange: <see cref="RelevantDate"/> is the first day of the latest
/// month, <see cref="LatestMonthTotalMinor"/> is its signed total,
/// <see cref="TrailingMedianMinor"/> is the trailing median magnitude, and
/// <see cref="VariancePercent"/> is the percentage deviation of magnitudes.</item>
/// </list>
/// Amounts are in minor units, matching <see cref="AccountPosting.AmountMinor"/>.
/// </summary>
public sealed record ReviewFinding(
    ReviewFindingKind Kind,
    Guid AccountId,
    AuditReason SuggestedReason,
    string Explanation,
    DateOnly? RelevantDate,
    DateOnly? LastActivityDate,
    int? DaysSinceLastActivity,
    int? MonthlyOccurrenceCount,
    long? LatestMonthTotalMinor,
    decimal? TrailingMedianMinor,
    decimal? VariancePercent);
