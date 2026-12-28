using TheBook.Core.Audit;

namespace TheBook.Core.Tests;

public class ReviewScanTests
{
    private static readonly Guid AccountA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid AccountB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid AccountC = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static AccountPosting Posting(Guid account, int year, int month, int day, long amountMinor = 1000)
        => new(account, new DateOnly(year, month, day), amountMinor);

    private static IReadOnlyList<ReviewFinding> Scan(
        int asOfYear, int asOfMonth, int asOfDay,
        Guid[] accounts,
        AccountPosting[] postings,
        ReviewScanOptions? options = null)
        => ReviewScan.Scan(new DateOnly(asOfYear, asOfMonth, asOfDay), accounts, postings, options);

    // ---------- Options ----------

    [Fact]
    public void Default_options_match_the_roadmap_thresholds()
    {
        var options = new ReviewScanOptions();

        Assert.Equal(45, options.DormancyDays);
        Assert.Equal(3, options.RecurringLookbackMonths);
        Assert.Equal(2, options.RecurringMinOccurrences);
        Assert.Equal(40m, options.VarianceThresholdPercent);
        Assert.Equal(3, options.VarianceMinHistoryMonths);
        Assert.Equal(6, options.VarianceLookbackMonths);
    }

    [Theory]
    [InlineData(0, 3, 2, 40, 3, 6)]       // DormancyDays < 1
    [InlineData(45, 0, 2, 40, 3, 6)]      // RecurringLookbackMonths < 1
    [InlineData(45, 3, 0, 40, 3, 6)]      // RecurringMinOccurrences < 1
    [InlineData(45, 3, 4, 40, 3, 6)]      // RecurringMinOccurrences > lookback
    [InlineData(45, 3, 2, -1, 3, 6)]      // VarianceThresholdPercent < 0
    [InlineData(45, 3, 2, 40, 0, 6)]      // VarianceMinHistoryMonths < 1
    [InlineData(45, 3, 2, 40, 3, 0)]      // VarianceLookbackMonths < 1
    [InlineData(45, 3, 2, 40, 4, 3)]      // VarianceMinHistoryMonths > lookback
    public void Invalid_options_throw(
        int dormancy, int recurringLookback, int recurringMin,
        decimal varianceThreshold, int varianceMinHistory, int varianceLookback)
    {
        var options = new ReviewScanOptions(
            DormancyDays: dormancy,
            RecurringLookbackMonths: recurringLookback,
            RecurringMinOccurrences: recurringMin,
            VarianceThresholdPercent: varianceThreshold,
            VarianceMinHistoryMonths: varianceMinHistory,
            VarianceLookbackMonths: varianceLookback);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Scan(2026, 6, 15, new[] { AccountA }, Array.Empty<AccountPosting>(), options));
    }

    [Fact]
    public void Null_universe_or_postings_throw()
    {
        var asOf = new DateOnly(2026, 6, 15);
        Assert.Throws<ArgumentNullException>(() =>
            ReviewScan.Scan(asOf, null!, Array.Empty<AccountPosting>()));
        Assert.Throws<ArgumentNullException>(() =>
            ReviewScan.Scan(asOf, new[] { AccountA }, null!));
        Assert.Throws<ArgumentNullException>(() =>
            ReviewScan.Scan(asOf, (IReadOnlyList<AccountPosting>)null!));
    }

    // ---------- Dormancy ----------

    [Fact]
    public void Dormant_account_with_no_postings_in_the_window_is_flagged()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[] { Posting(AccountA, 2026, 4, 15) });

        var finding = Assert.Single(findings);
        Assert.Equal(ReviewFindingKind.DormantAccount, finding.Kind);
        Assert.Equal(AccountA, finding.AccountId);
        Assert.Equal(AuditReason.Other, finding.SuggestedReason);
        Assert.Equal(new DateOnly(2026, 4, 15), finding.RelevantDate);
        Assert.Equal(new DateOnly(2026, 4, 15), finding.LastActivityDate);
        Assert.Equal(61, finding.DaysSinceLastActivity);
        Assert.Contains("61", finding.Explanation);
        Assert.Contains("2026-04-15", finding.Explanation);
    }

    [Fact]
    public void Posting_exactly_at_the_dormancy_boundary_is_not_dormant()
    {
        // 2026-05-01 is exactly 45 days before 2026-06-15: still inside the window.
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[] { Posting(AccountA, 2026, 5, 1) });

        Assert.Empty(findings);
    }

    [Fact]
    public void Posting_one_day_past_the_dormancy_boundary_is_dormant()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[] { Posting(AccountA, 2026, 4, 30) });

        var finding = Assert.Single(findings);
        Assert.Equal(46, finding.DaysSinceLastActivity);
    }

    [Fact]
    public void Recently_active_account_is_not_dormant()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[] { Posting(AccountA, 2026, 6, 15) });

        Assert.Empty(findings);
    }

    [Fact]
    public void Account_with_no_history_is_never_dormant()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA, AccountB },
            new[] { Posting(AccountA, 2026, 6, 10) });

        Assert.Empty(findings);
    }

    [Fact]
    public void Future_and_zero_amount_postings_do_not_count_as_activity()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA, AccountB, AccountC },
            new[]
            {
                Posting(AccountA, 2026, 7, 1),        // future only: zero eligible history.
                Posting(AccountB, 2026, 6, 10, 0),    // zero amount only: zero eligible history.
                Posting(AccountC, 2026, 4, 15),       // eligible and old.
                Posting(AccountC, 2026, 7, 1),        // future: must not rescue dormancy.
            });

        var finding = Assert.Single(findings);
        Assert.Equal(AccountC, finding.AccountId);
        Assert.Equal(new DateOnly(2026, 4, 15), finding.LastActivityDate);
    }

    // ---------- Recurring stopped ----------

    [Fact]
    public void Recurring_account_missing_the_expected_month_is_flagged()
    {
        // As of mid-June with defaults (lookback 3, min 2): active March + April,
        // missing May (expected) and still nothing in June.
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 3, 10),
                Posting(AccountA, 2026, 4, 10),
            });

        var finding = Assert.Single(findings, f => f.Kind == ReviewFindingKind.RecurringStopped);
        Assert.Equal(AuditReason.RecurringStopped, finding.SuggestedReason);
        Assert.Equal(new DateOnly(2026, 5, 1), finding.RelevantDate);
        Assert.Equal(new DateOnly(2026, 4, 10), finding.LastActivityDate);
        Assert.Equal(2, finding.MonthlyOccurrenceCount);
        Assert.Contains("2026-05", finding.Explanation);
    }

    [Fact]
    public void Posting_in_the_expected_month_is_not_recurring_stopped()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 3, 10),
                Posting(AccountA, 2026, 4, 10),
                Posting(AccountA, 2026, 5, 10),
            });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.RecurringStopped);
    }

    [Fact]
    public void Posting_in_the_current_month_clears_a_skipped_expected_month()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 3, 10),
                Posting(AccountA, 2026, 4, 10),
                Posting(AccountA, 2026, 6, 5),
            });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.RecurringStopped);
    }

    [Fact]
    public void A_single_prior_month_is_not_enough_for_recurring()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[] { Posting(AccountA, 2026, 3, 10) });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.RecurringStopped);
    }

    [Fact]
    public void Activity_before_the_lookback_window_does_not_count_toward_recurring()
    {
        // February is outside the March-May window, so only March counts (1 < 2).
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 2, 10),
                Posting(AccountA, 2026, 3, 10),
            });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.RecurringStopped);
    }

    [Fact]
    public void Recurring_honours_custom_lookback_and_minimum()
    {
        var options = new ReviewScanOptions(RecurringLookbackMonths: 6, RecurringMinOccurrences: 4);
        AccountPosting[] Postings(params (int Year, int Month)[] months)
            => months.Select(m => Posting(AccountA, m.Year, m.Month, 10)).ToArray();

        // Window Dec 2025 - May 2026: four active months, May missing, nothing in June.
        var flagged = Scan(2026, 6, 15, new[] { AccountA },
            Postings((2025, 12), (2026, 1), (2026, 3), (2026, 4)), options);
        var finding = Assert.Single(flagged, f => f.Kind == ReviewFindingKind.RecurringStopped);
        Assert.Equal(4, finding.MonthlyOccurrenceCount);

        // Only three active months in the window: below the custom minimum.
        var quiet = Scan(2026, 6, 15, new[] { AccountA },
            Postings((2025, 12), (2026, 1), (2026, 4)), options);
        Assert.DoesNotContain(quiet, f => f.Kind == ReviewFindingKind.RecurringStopped);
    }

    [Fact]
    public void Recurring_cannot_fire_when_the_minimum_equals_the_lookback()
    {
        // The expected month must be inactive, so 3-of-3 can never be satisfied.
        var options = new ReviewScanOptions(RecurringLookbackMonths: 3, RecurringMinOccurrences: 3);

        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 3, 10),
                Posting(AccountA, 2026, 4, 10),
            },
            options);

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.RecurringStopped);
    }

    // ---------- Sudden pattern change ----------

    [Fact]
    public void Latest_month_deviating_from_the_trailing_median_is_flagged()
    {
        var findings = Scan(2026, 4, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, 1000),
                Posting(AccountA, 2026, 2, 10, 1100),
                Posting(AccountA, 2026, 3, 10, 900),
                Posting(AccountA, 2026, 4, 10, 2000),
            });

        var finding = Assert.Single(findings);
        Assert.Equal(ReviewFindingKind.SuddenPatternChange, finding.Kind);
        Assert.Equal(AuditReason.PatternChange, finding.SuggestedReason);
        Assert.Equal(new DateOnly(2026, 4, 1), finding.RelevantDate);
        Assert.Equal(2000L, finding.LatestMonthTotalMinor);
        Assert.Equal(1000m, finding.TrailingMedianMinor);
        Assert.Equal(100m, finding.VariancePercent);
    }

    [Fact]
    public void Latest_month_within_the_threshold_is_not_flagged()
    {
        var findings = Scan(2026, 4, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, 1000),
                Posting(AccountA, 2026, 2, 10, 1100),
                Posting(AccountA, 2026, 3, 10, 900),
                Posting(AccountA, 2026, 4, 10, 1300),
            });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
    }

    [Fact]
    public void Deviation_exactly_at_the_threshold_is_not_flagged_but_above_it_is()
    {
        AccountPosting[] Trailing() => new[]
        {
            Posting(AccountA, 2026, 1, 10, 1000),
            Posting(AccountA, 2026, 2, 10, 1000),
            Posting(AccountA, 2026, 3, 10, 1000),
        };

        var atThreshold = Scan(2026, 4, 20, new[] { AccountA },
            Trailing().Append(Posting(AccountA, 2026, 4, 10, 1400)).ToArray());
        Assert.DoesNotContain(atThreshold, f => f.Kind == ReviewFindingKind.SuddenPatternChange);

        var aboveThreshold = Scan(2026, 4, 20, new[] { AccountA },
            Trailing().Append(Posting(AccountA, 2026, 4, 10, 1401)).ToArray());
        var finding = Assert.Single(aboveThreshold, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
        Assert.Equal(40.1m, finding.VariancePercent);
    }

    [Fact]
    public void Variance_needs_the_minimum_trailing_history()
    {
        // Only two trailing months: even a doubling must not fire with the default minimum of 3.
        var findings = Scan(2026, 3, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, 1000),
                Posting(AccountA, 2026, 2, 10, 1000),
                Posting(AccountA, 2026, 3, 10, 5000),
            });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
    }

    [Fact]
    public void Zero_trailing_median_never_fires()
    {
        // Each trailing month nets to zero, so the median magnitude is zero.
        AccountPosting[] NetZeroMonth(int month) => new[]
        {
            Posting(AccountA, 2026, month, 5, 500),
            Posting(AccountA, 2026, month, 20, -500),
        };

        var findings = Scan(2026, 4, 20,
            new[] { AccountA },
            NetZeroMonth(1).Concat(NetZeroMonth(2)).Concat(NetZeroMonth(3))
                .Append(Posting(AccountA, 2026, 4, 10, 5000))
                .ToArray());

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
    }

    [Fact]
    public void Consistently_signed_magnitudes_are_compared_regardless_of_sign()
    {
        var findings = Scan(2026, 4, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, -1000),
                Posting(AccountA, 2026, 2, 10, -1000),
                Posting(AccountA, 2026, 3, 10, -1000),
                Posting(AccountA, 2026, 4, 10, -2000),
            });

        var finding = Assert.Single(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
        Assert.Equal(-2000L, finding.LatestMonthTotalMinor);
        Assert.Equal(100m, finding.VariancePercent);
    }

    [Fact]
    public void A_pure_sign_reversal_of_similar_magnitude_does_not_fire()
    {
        var findings = Scan(2026, 4, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, 1000),
                Posting(AccountA, 2026, 2, 10, 1000),
                Posting(AccountA, 2026, 3, 10, 1000),
                Posting(AccountA, 2026, 4, 10, -1000),
            });

        Assert.DoesNotContain(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
    }

    [Fact]
    public void Monthly_total_is_the_signed_sum_within_the_month()
    {
        var findings = Scan(2026, 4, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, 1500),
                Posting(AccountA, 2026, 1, 12, -500),
                Posting(AccountA, 2026, 2, 10, 1000),
                Posting(AccountA, 2026, 3, 10, 1000),
                Posting(AccountA, 2026, 4, 10, 600),
                Posting(AccountA, 2026, 4, 12, -500),
            });

        var finding = Assert.Single(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
        Assert.Equal(100L, finding.LatestMonthTotalMinor);
        Assert.Equal(90m, finding.VariancePercent);
    }

    [Fact]
    public void Even_trailing_history_uses_the_average_of_the_two_middles()
    {
        var findings = Scan(2026, 5, 20,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 1, 10, 1000),
                Posting(AccountA, 2026, 2, 10, 2000),
                Posting(AccountA, 2026, 3, 10, 3000),
                Posting(AccountA, 2026, 4, 10, 4000),
                Posting(AccountA, 2026, 5, 10, 5000),
            });

        var finding = Assert.Single(findings, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
        Assert.Equal(2500m, finding.TrailingMedianMinor);
        Assert.Equal(100m, finding.VariancePercent);
    }

    [Fact]
    public void Variance_lookback_limits_the_trailing_months()
    {
        AccountPosting[] Data() => new[]
        {
            Posting(AccountA, 2026, 1, 10, 800),
            Posting(AccountA, 2026, 2, 10, 1000),
            Posting(AccountA, 2026, 3, 10, 1200),
            Posting(AccountA, 2026, 4, 10, 1500),
        };

        // Default lookback 6: median of (800, 1000, 1200) is 1000; 1500 deviates 50%.
        var flagged = Scan(2026, 4, 20, new[] { AccountA }, Data());
        Assert.Contains(flagged, f => f.Kind == ReviewFindingKind.SuddenPatternChange);

        // Lookback 2: median of (1000, 1200) is 1100; 1500 deviates ~36% and stays quiet.
        var options = new ReviewScanOptions(VarianceMinHistoryMonths: 2, VarianceLookbackMonths: 2);
        var quiet = Scan(2026, 4, 20, new[] { AccountA }, Data(), options);
        Assert.DoesNotContain(quiet, f => f.Kind == ReviewFindingKind.SuddenPatternChange);
    }

    // ---------- Whole-scan behaviour ----------

    [Fact]
    public void Empty_inputs_produce_no_findings()
    {
        Assert.Empty(Scan(2026, 6, 15, Array.Empty<Guid>(), Array.Empty<AccountPosting>()));
        Assert.Empty(Scan(2026, 6, 15,
            new[] { AccountA, AccountB }, Array.Empty<AccountPosting>()));
    }

    [Fact]
    public void Postings_for_accounts_outside_the_universe_are_ignored()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA },
            new[] { Posting(AccountB, 2026, 1, 10) });

        Assert.Empty(findings);
    }

    [Fact]
    public void Postings_after_the_as_of_date_are_ignored_entirely()
    {
        var findings = Scan(2026, 2, 15,
            new[] { AccountA },
            new[]
            {
                Posting(AccountA, 2026, 3, 10),
                Posting(AccountA, 2026, 4, 10),
            });

        Assert.Empty(findings);
    }

    [Fact]
    public void Duplicate_account_ids_collapse_to_one_account()
    {
        var findings = Scan(2026, 6, 15,
            new[] { AccountA, AccountA },
            new[] { Posting(AccountA, 2026, 4, 15) });

        Assert.Single(findings);
    }

    [Fact]
    public void Findings_sort_by_kind_then_account_and_accounts_may_repeat()
    {
        // AccountA: monthly March + April, then silence -> dormant and recurring-stopped.
        // AccountB: one April posting -> dormant only.
        AccountPosting[] Data() => new[]
        {
            Posting(AccountA, 2026, 4, 10),
            Posting(AccountB, 2026, 4, 20),
            Posting(AccountA, 2026, 3, 10),
        };

        var forward = Scan(2026, 6, 15, new[] { AccountB, AccountA }, Data());
        var reversed = ReviewScan.Scan(
            new DateOnly(2026, 6, 15),
            new[] { AccountA, AccountB },
            Data().Reverse().ToArray());

        Assert.Equal(forward, reversed);
        Assert.Equal(
            new[]
            {
                (ReviewFindingKind.DormantAccount, AccountA),
                (ReviewFindingKind.DormantAccount, AccountB),
                (ReviewFindingKind.RecurringStopped, AccountA),
            },
            forward.Select(f => (f.Kind, f.AccountId)).ToArray());
        Assert.All(forward, f => Assert.False(string.IsNullOrWhiteSpace(f.Explanation)));
    }

    [Fact]
    public void Convenience_overload_derives_the_universe_from_postings()
    {
        var findings = ReviewScan.Scan(
            new DateOnly(2026, 6, 15),
            new[] { Posting(AccountA, 2026, 4, 15) });

        var finding = Assert.Single(findings);
        Assert.Equal(ReviewFindingKind.DormantAccount, finding.Kind);
        Assert.Equal(AccountA, finding.AccountId);
    }
}
