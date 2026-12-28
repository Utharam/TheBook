namespace TheBook.Core.Audit;

/// <summary>
/// Pure, on-demand Review scan heuristics (roadmap 3.3). The scan reads no clock and
/// touches no database or UI: the as-of date, the account universe, and every posting
/// are supplied by the caller. The same inputs always produce the same findings,
/// sorted by kind (in <see cref="ReviewFindingKind"/> declaration order) then account id.
/// Findings are independent prompts; one account may produce several kinds.
/// </summary>
/// <remarks>
/// Eligible postings are those for an account in the supplied universe, dated on or
/// before the as-of date, with a non-zero amount. Future-dated and zero-amount
/// postings never count as activity, and postings for accounts outside the universe
/// are ignored. Monthly totals are signed sums per calendar month; variance compares
/// magnitudes, so a pure sign reversal of similar size does not fire.
/// </remarks>
public static class ReviewScan
{
    /// <summary>
    /// Scans <paramref name="accountIds"/> (the full universe, including accounts with
    /// no activity, which are representable and simply produce no dormant finding)
    /// against <paramref name="postings"/> as of <paramref name="asOf"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its permitted range.</exception>
    public static IReadOnlyList<ReviewFinding> Scan(
        DateOnly asOf,
        IReadOnlyList<Guid> accountIds,
        IReadOnlyList<AccountPosting> postings,
        ReviewScanOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        ArgumentNullException.ThrowIfNull(postings);
        options ??= new ReviewScanOptions();
        ValidateOptions(options);

        // The supplied universe defines the scan; duplicate ids collapse to one account.
        var universe = new HashSet<Guid>();
        foreach (var accountId in accountIds)
            universe.Add(accountId);

        var eligibleByAccount = new Dictionary<Guid, List<AccountPosting>>();
        foreach (var posting in postings)
        {
            if (!universe.Contains(posting.AccountId))
                continue;
            if (posting.Date > asOf || posting.AmountMinor == 0)
                continue;

            if (!eligibleByAccount.TryGetValue(posting.AccountId, out var list))
            {
                list = new List<AccountPosting>();
                eligibleByAccount[posting.AccountId] = list;
            }

            list.Add(posting);
        }

        foreach (var list in eligibleByAccount.Values)
            list.Sort(static (a, b) =>
            {
                var byDate = a.Date.CompareTo(b.Date);
                return byDate != 0 ? byDate : a.AmountMinor.CompareTo(b.AmountMinor);
            });

        var findings = new List<ReviewFinding>();
        foreach (var accountId in universe)
        {
            var eligible = eligibleByAccount.TryGetValue(accountId, out var list)
                ? list
                : (IReadOnlyList<AccountPosting>)Array.Empty<AccountPosting>();

            AddDormantFinding(asOf, accountId, eligible, options, findings);
            AddRecurringStoppedFinding(asOf, accountId, eligible, options, findings);
            AddSuddenPatternChangeFinding(accountId, eligible, options, findings);
        }

        findings.Sort(static (a, b) =>
        {
            var byKind = a.Kind.CompareTo(b.Kind);
            return byKind != 0 ? byKind : a.AccountId.CompareTo(b.AccountId);
        });

        return findings;
    }

    /// <summary>
    /// Convenience overload that derives the account universe from the postings.
    /// Accounts with no activity cannot be represented this way; use the universe
    /// overload for those.
    /// </summary>
    public static IReadOnlyList<ReviewFinding> Scan(
        DateOnly asOf,
        IReadOnlyList<AccountPosting> postings,
        ReviewScanOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(postings);
        var accountIds = new List<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var posting in postings)
        {
            if (seen.Add(posting.AccountId))
                accountIds.Add(posting.AccountId);
        }

        return Scan(asOf, accountIds, postings, options);
    }

    private static void AddDormantFinding(
        DateOnly asOf,
        Guid accountId,
        IReadOnlyList<AccountPosting> eligible,
        ReviewScanOptions options,
        List<ReviewFinding> findings)
    {
        // Zero-history accounts are never dormant: never used is not the same as gone quiet.
        if (eligible.Count == 0)
            return;

        var lastActivity = eligible[^1].Date;
        var daysSince = asOf.DayNumber - lastActivity.DayNumber;
        if (daysSince <= options.DormancyDays)
            return;

        findings.Add(new ReviewFinding(
            ReviewFindingKind.DormantAccount,
            accountId,
            AuditReason.Other,
            FormattableString.Invariant(
                $"No postings for {daysSince} days: last activity {lastActivity:yyyy-MM-dd} exceeds the {options.DormancyDays}-day dormancy window."),
            RelevantDate: lastActivity,
            LastActivityDate: lastActivity,
            DaysSinceLastActivity: daysSince,
            MonthlyOccurrenceCount: null,
            LatestMonthTotalMinor: null,
            TrailingMedianMinor: null,
            VariancePercent: null));
    }

    private static void AddRecurringStoppedFinding(
        DateOnly asOf,
        Guid accountId,
        IReadOnlyList<AccountPosting> eligible,
        ReviewScanOptions options,
        List<ReviewFinding> findings)
    {
        if (eligible.Count == 0)
            return;

        var asOfMonthStart = MonthStart(asOf);
        var expectedMonthStart = asOfMonthStart.AddMonths(-1);
        var windowStart = expectedMonthStart.AddMonths(-(options.RecurringLookbackMonths - 1));

        var activeMonths = new HashSet<DateOnly>();
        var hasExpectedMonthPosting = false;
        var hasCurrentMonthPosting = false;
        foreach (var posting in eligible)
        {
            var month = MonthStart(posting.Date);
            if (month == expectedMonthStart)
                hasExpectedMonthPosting = true;
            if (month == asOfMonthStart)
                hasCurrentMonthPosting = true;
            if (month >= windowStart && month <= expectedMonthStart)
                activeMonths.Add(month);
        }

        // The last completed month (the expected month) is missing, and the current
        // month-to-date is still empty, despite regular activity earlier in the window.
        if (hasExpectedMonthPosting || hasCurrentMonthPosting)
            return;
        if (activeMonths.Count < options.RecurringMinOccurrences)
            return;

        var lastActivity = eligible[^1].Date;
        findings.Add(new ReviewFinding(
            ReviewFindingKind.RecurringStopped,
            accountId,
            AuditReason.RecurringStopped,
            FormattableString.Invariant(
                $"Monthly postings in {activeMonths.Count} of the last {options.RecurringLookbackMonths} months, but none in {expectedMonthStart:yyyy-MM} or so far in {asOfMonthStart:yyyy-MM}; last activity {lastActivity:yyyy-MM-dd}."),
            RelevantDate: expectedMonthStart,
            LastActivityDate: lastActivity,
            DaysSinceLastActivity: null,
            MonthlyOccurrenceCount: activeMonths.Count,
            LatestMonthTotalMinor: null,
            TrailingMedianMinor: null,
            VariancePercent: null));
    }

    private static void AddSuddenPatternChangeFinding(
        Guid accountId,
        IReadOnlyList<AccountPosting> eligible,
        ReviewScanOptions options,
        List<ReviewFinding> findings)
    {
        if (eligible.Count == 0)
            return;

        var totalsByMonth = new Dictionary<DateOnly, long>();
        foreach (var posting in eligible)
        {
            var month = MonthStart(posting.Date);
            totalsByMonth[month] = totalsByMonth.TryGetValue(month, out var total)
                ? checked(total + posting.AmountMinor)
                : posting.AmountMinor;
        }

        var monthStarts = totalsByMonth.Keys.ToList();
        monthStarts.Sort();

        // The latest month is the month of the most recent posting; it may be the
        // current (still partial) month when the account posted recently.
        var latestMonthStart = monthStarts[^1];
        var latestTotal = totalsByMonth[latestMonthStart];

        var trailingMagnitudes = monthStarts
            .Where(month => month < latestMonthStart)
            .OrderByDescending(static month => month)
            .Take(options.VarianceLookbackMonths)
            .Select(month => Magnitude(totalsByMonth[month]))
            .ToList();

        if (trailingMagnitudes.Count < options.VarianceMinHistoryMonths)
            return;

        var median = Median(trailingMagnitudes);
        if (median == 0m)
            return;

        var latestMagnitude = Magnitude(latestTotal);
        var variancePercent = decimal.Abs(latestMagnitude - median) / median * 100m;
        if (variancePercent <= options.VarianceThresholdPercent)
            return;

        findings.Add(new ReviewFinding(
            ReviewFindingKind.SuddenPatternChange,
            accountId,
            AuditReason.PatternChange,
            FormattableString.Invariant(
                $"Latest month ({latestMonthStart:yyyy-MM}) total magnitude {latestMagnitude:0.##} deviates {variancePercent:0.#}% from the trailing median {median:0.##} (threshold {options.VarianceThresholdPercent:0.##}%)."),
            RelevantDate: latestMonthStart,
            LastActivityDate: eligible[^1].Date,
            DaysSinceLastActivity: null,
            MonthlyOccurrenceCount: null,
            LatestMonthTotalMinor: latestTotal,
            TrailingMedianMinor: median,
            VariancePercent: variancePercent));
    }

    private static void ValidateOptions(ReviewScanOptions options)
    {
        if (options.DormancyDays < 1)
            throw new ArgumentOutOfRangeException(nameof(options.DormancyDays), options.DormancyDays, "DormancyDays must be at least 1.");
        if (options.RecurringLookbackMonths < 1)
            throw new ArgumentOutOfRangeException(nameof(options.RecurringLookbackMonths), options.RecurringLookbackMonths, "RecurringLookbackMonths must be at least 1.");
        if (options.RecurringMinOccurrences < 1)
            throw new ArgumentOutOfRangeException(nameof(options.RecurringMinOccurrences), options.RecurringMinOccurrences, "RecurringMinOccurrences must be at least 1.");
        if (options.RecurringMinOccurrences > options.RecurringLookbackMonths)
            throw new ArgumentOutOfRangeException(nameof(options.RecurringMinOccurrences), options.RecurringMinOccurrences, "RecurringMinOccurrences must not exceed RecurringLookbackMonths.");
        if (options.VarianceThresholdPercent < 0m)
            throw new ArgumentOutOfRangeException(nameof(options.VarianceThresholdPercent), options.VarianceThresholdPercent, "VarianceThresholdPercent must be at least 0.");
        if (options.VarianceMinHistoryMonths < 1)
            throw new ArgumentOutOfRangeException(nameof(options.VarianceMinHistoryMonths), options.VarianceMinHistoryMonths, "VarianceMinHistoryMonths must be at least 1.");
        if (options.VarianceLookbackMonths < 1)
            throw new ArgumentOutOfRangeException(nameof(options.VarianceLookbackMonths), options.VarianceLookbackMonths, "VarianceLookbackMonths must be at least 1.");
        if (options.VarianceMinHistoryMonths > options.VarianceLookbackMonths)
            throw new ArgumentOutOfRangeException(nameof(options.VarianceMinHistoryMonths), options.VarianceMinHistoryMonths, "VarianceMinHistoryMonths must not exceed VarianceLookbackMonths.");
    }

    private static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);

    private static decimal Magnitude(long amountMinor)
        => amountMinor >= 0 ? amountMinor : -(decimal)amountMinor;

    private static decimal Median(List<decimal> magnitudes)
    {
        magnitudes.Sort();
        var middle = magnitudes.Count / 2;
        return magnitudes.Count % 2 == 1
            ? magnitudes[middle]
            : (magnitudes[middle - 1] + magnitudes[middle]) / 2m;
    }
}
