using System.Globalization;
using Dapper;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// One ledger statement row. Debit and credit are positive magnitudes; the running balance is
/// signed (negative is debit, positive is credit).
/// </summary>
public sealed record LedgerLine(
    Guid VoucherId,
    DateOnly Date,
    VoucherType Type,
    string Number,
    string? Narration,
    string? Reference,
    long DebitMinor,
    long CreditMinor,
    long RunningMinor);

public sealed record LedgerReport(
    Guid AccountId,
    long OpeningMinor,
    IReadOnlyList<LedgerLine> Lines,
    long ClosingMinor);

/// <summary>
/// Builds an account statement: opening balance from lines before the period, rows in date
/// order with a running signed balance, and the closing balance.
/// </summary>
public sealed class LedgerService
{
    public async Task<LedgerReport> GetAsync(
        BookSession session,
        Guid accountId,
        DateOnly start,
        DateOnly end,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var account = accountId.ToString("N", CultureInfo.InvariantCulture);
        var parameters = new
        {
            account,
            start = Date(start),
            end = Date(end),
        };

        var opening = await session.Connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                """
                SELECT COALESCE(SUM(l.amount_minor), 0)
                FROM voucher_lines l
                JOIN vouchers v ON v.id = l.voucher_id
                WHERE l.account_id = @account AND v.date < @start;
                """,
                parameters,
                cancellationToken: ct));

        var rows = await session.Connection.QueryAsync<LedgerRow>(
            new CommandDefinition(
                """
                SELECT v.id, v.date, v.type, v.number, v.narration, v.reference, l.amount_minor
                FROM voucher_lines l
                JOIN vouchers v ON v.id = l.voucher_id
                WHERE l.account_id = @account
                  AND v.date >= @start AND v.date <= @end
                ORDER BY v.date, v.number, l.sort_order;
                """,
                parameters,
                cancellationToken: ct));

        var lines = new List<LedgerLine>();
        long running = opening;
        foreach (var row in rows)
        {
            var debit = row.amount_minor < 0 ? -row.amount_minor : 0;
            var credit = row.amount_minor > 0 ? row.amount_minor : 0;
            running += row.amount_minor;

            lines.Add(new LedgerLine(
                Guid.ParseExact(row.id, "N"),
                DateOnly.ParseExact(row.date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Enum.Parse<VoucherType>(row.type),
                row.number,
                row.narration,
                row.reference,
                debit,
                credit,
                running));
        }

        return new LedgerReport(accountId, opening, lines, running);
    }

    private static string Date(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record LedgerRow(
        string id,
        string date,
        string type,
        string number,
        string? narration,
        string? reference,
        long amount_minor);
}
