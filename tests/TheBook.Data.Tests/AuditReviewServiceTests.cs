using Dapper;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Data.Audit;

namespace TheBook.Data.Tests;

public sealed class AuditReviewServiceTests : PostingTestBase
{
    [Fact]
    public async Task Scan_reports_dormant_accounts_from_posted_history()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var posted = await new PostingService(session).PostManualAsync(
            Draft(-1000, 1000, new DateOnly(2026, 4, 2)));
        Assert.True(posted.Success);

        var findings = await new AuditReviewService(session).ScanAsync(
            new DateOnly(2026, 4, 20),
            new ReviewScanOptions(DormancyDays: 5));

        Assert.Equal(2, findings.Count);
        Assert.All(findings, finding =>
        {
            Assert.Equal(ReviewFindingKind.DormantAccount, finding.Kind);
            Assert.Equal(new DateOnly(2026, 4, 2), finding.LastActivityDate);
            Assert.Equal(18, finding.DaysSinceLastActivity);
            Assert.Equal(AuditReason.Other, finding.SuggestedReason);
        });
        Assert.Equal(
            new[] { CashId, SalesId }.OrderBy(id => id).ToList(),
            findings.Select(finding => finding.AccountId).ToList());
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_notes;"));
    }

    [Fact]
    public async Task Scan_reports_nothing_for_accounts_without_eligible_postings()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new AuditReviewService(session);

        Assert.Empty(await service.ScanAsync(
            new DateOnly(2026, 4, 20),
            new ReviewScanOptions(DormancyDays: 5)));

        var posted = await new PostingService(session).PostManualAsync(
            Draft(-1000, 1000, new DateOnly(2026, 4, 25)));
        Assert.True(posted.Success);

        // A posting after the as-of date does not count as activity yet.
        Assert.Empty(await service.ScanAsync(
            new DateOnly(2026, 4, 20),
            new ReviewScanOptions(DormancyDays: 5)));

        var later = await service.ScanAsync(
            new DateOnly(2026, 5, 10),
            new ReviewScanOptions(DormancyDays: 5));
        Assert.Equal(2, later.Count);
        Assert.All(later, finding => Assert.Equal(new DateOnly(2026, 4, 25), finding.LastActivityDate));
    }
}
