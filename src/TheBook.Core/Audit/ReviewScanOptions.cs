namespace TheBook.Core.Audit;

/// <summary>
/// One signed posting supplied to <see cref="ReviewScan"/>: the account, the posting
/// date, and the signed amount in minor units (the same convention as voucher lines).
/// </summary>
public sealed record AccountPosting(Guid AccountId, DateOnly Date, long AmountMinor);

/// <summary>
/// Thresholds for <see cref="ReviewScan"/>. The defaults mirror the roadmap:
/// dormancy 45 days, recurring lookback 3 months, variance ±40% from the trailing median.
/// </summary>
/// <param name="DormancyDays">
/// An account is dormant when its most recent eligible posting is strictly more than
/// this many days before the as-of date. A posting exactly this many days ago is still
/// inside the window and is not dormant. Must be at least 1.
/// </param>
/// <param name="RecurringLookbackMonths">
/// Number of completed calendar months, ending with the month before the as-of month,
/// examined for recurring activity. Must be at least 1; use at least 2 for the
/// recurring-stopped check ever to fire.
/// </param>
/// <param name="RecurringMinOccurrences">
/// Minimum number of distinct active months inside the lookback window for an account
/// to count as recurring. Because the final month of the window must be inactive for
/// the check to fire, this must be less than <paramref name="RecurringLookbackMonths"/>
/// to ever fire; the default (2 of 3) means both earlier months were active.
/// Must be at least 1 and at most <paramref name="RecurringLookbackMonths"/>.
/// </param>
/// <param name="VarianceThresholdPercent">
/// A sudden pattern change fires when the latest month's magnitude deviates from the
/// trailing median magnitude by strictly more than this percent. Must be at least 0.
/// </param>
/// <param name="VarianceMinHistoryMonths">
/// Minimum number of trailing active months required before a variance can fire.
/// Must be at least 1 and at most <paramref name="VarianceLookbackMonths"/>.
/// </param>
/// <param name="VarianceLookbackMonths">
/// Maximum number of most-recent active months before the latest month whose
/// magnitudes form the trailing median. Must be at least 1.
/// </param>
public sealed record ReviewScanOptions(
    int DormancyDays = 45,
    int RecurringLookbackMonths = 3,
    int RecurringMinOccurrences = 2,
    decimal VarianceThresholdPercent = 40m,
    int VarianceMinHistoryMonths = 3,
    int VarianceLookbackMonths = 6);
