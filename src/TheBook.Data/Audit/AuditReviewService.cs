using System.Globalization;
using Dapper;
using TheBook.Core.Audit;

namespace TheBook.Data.Audit;

/// <summary>
/// Read-only bridge between the book database and <see cref="ReviewScan"/>: loads
/// the account universe and signed voucher-line postings, then runs the pure scan.
/// Scanning never writes to the book.
/// </summary>
public sealed class AuditReviewService(BookSession session)
{
    public async Task<IReadOnlyList<ReviewFinding>> ScanAsync(
        DateOnly asOf,
        ReviewScanOptions? options = null,
        CancellationToken ct = default)
    {
        var accountRows = await session.Connection.QueryAsync<string>(
            new CommandDefinition(
                "SELECT id FROM accounts ORDER BY code, id;",
                cancellationToken: ct));
        var accountIds = accountRows
            .Select(id => Guid.ParseExact(id, "N"))
            .ToList();

        var postingRows = await session.Connection.QueryAsync<PostingRow>(
            new CommandDefinition(
                """
                SELECT l.account_id AS accountid, v.date AS date, l.amount_minor AS amountminor
                FROM voucher_lines l
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE v.date <= @asOf
                ORDER BY v.date, l.voucher_id, l.sort_order;
                """,
                new { asOf = asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                cancellationToken: ct));
        var postings = postingRows
            .Select(row => new AccountPosting(
                Guid.ParseExact(row.accountid, "N"),
                DateOnly.ParseExact(row.date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.amountminor))
            .ToList();

        return ReviewScan.Scan(asOf, accountIds, postings, options);
    }

    private sealed record PostingRow(string accountid, string date, long amountminor);
}
