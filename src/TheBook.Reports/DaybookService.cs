using System.Globalization;
using Dapper;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// One voucher in the daybook, with its lines and positive debit/credit totals.
/// </summary>
public sealed record DaybookEntry(
    Guid VoucherId,
    VoucherType Type,
    string Number,
    DateOnly Date,
    string? Narration,
    string? Reference,
    long DebitMinor,
    long CreditMinor,
    IReadOnlyList<VoucherLine> Lines);

/// <summary>
/// Returns the vouchers in an inclusive date window, optionally filtered by type and by a
/// case-insensitive search over number, narration, and reference. Each entry carries its lines
/// and positive per-voucher debit/credit totals.
/// </summary>
public sealed class DaybookService
{
    public async Task<IReadOnlyList<DaybookEntry>> GetAsync(
        BookSession session,
        DateOnly start,
        DateOnly end,
        VoucherType? type,
        string? search,
        CancellationToken ct = default,
        string? currencyCode = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        var currency = string.IsNullOrWhiteSpace(currencyCode)
            ? null
            : currencyCode.Trim().ToUpperInvariant();
        var parameters = new
        {
            start = Date(start),
            end = Date(end),
            type = type?.ToString(),
            currency,
        };

        var vouchers = (await session.Connection.QueryAsync<VoucherRow>(
            new CommandDefinition(
                """
                SELECT v.id, v.type, v.number, v.date, v.narration, v.reference
                FROM vouchers v
                WHERE v.date >= @start AND v.date <= @end
                  AND (@type IS NULL OR v.type = @type)
                  AND (@currency IS NULL OR EXISTS (
                      SELECT 1 FROM voucher_lines vl
                      WHERE vl.voucher_id = v.id
                        AND UPPER(vl.currency_code) = @currency))
                ORDER BY v.date, v.number;
                """,
                parameters,
                cancellationToken: ct))).ToList();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            vouchers = vouchers
                .Where(v => Matches(v.number, term)
                            || Matches(v.narration, term)
                            || Matches(v.reference, term))
                .ToList();
        }

        var lines = await session.Connection.QueryAsync<LineRow>(
            new CommandDefinition(
                """
                SELECT l.id, l.voucher_id, l.account_id, l.amount_minor, l.memo, l.sort_order,
                       l.currency_code, l.fx_rate, l.fx_amount_minor, l.fx_scale
                FROM voucher_lines l
                JOIN vouchers v ON v.id = l.voucher_id
                WHERE v.date >= @start AND v.date <= @end
                  AND (@type IS NULL OR v.type = @type)
                  AND (@currency IS NULL OR EXISTS (
                      SELECT 1 FROM voucher_lines vl
                      WHERE vl.voucher_id = v.id
                        AND UPPER(vl.currency_code) = @currency))
                ORDER BY l.voucher_id, l.sort_order;
                """,
                parameters,
                cancellationToken: ct));

        return BuildEntries(vouchers, lines);
    }

    /// <summary>
    /// Returns the newest <paramref name="limit"/> vouchers by date and number,
    /// each with its lines and positive debit/credit totals. The query is bounded
    /// in SQL; it never reads the whole daybook to take the tail.
    /// </summary>
    public async Task<IReadOnlyList<DaybookEntry>> GetRecentAsync(
        BookSession session,
        int limit,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                limit,
                "The limit must be at least 1.");
        }

        var parameters = new { limit };

        var vouchers = (await session.Connection.QueryAsync<VoucherRow>(
            new CommandDefinition(
                """
                SELECT id, type, number, date, narration, reference
                FROM vouchers
                ORDER BY date DESC, number DESC
                LIMIT @limit;
                """,
                parameters,
                cancellationToken: ct))).ToList();

        if (vouchers.Count == 0)
        {
            return [];
        }

        // Fetch lines for exactly the vouchers returned above. A second
        // LIMIT query could observe a different voucher set if a posting
        // lands between the reads.
        var ids = vouchers.Select(voucher => voucher.id).ToList();
        var lines = await session.Connection.QueryAsync<LineRow>(
            new CommandDefinition(
                """
                SELECT l.id, l.voucher_id, l.account_id, l.amount_minor, l.memo, l.sort_order,
                       l.currency_code, l.fx_rate, l.fx_amount_minor, l.fx_scale
                FROM voucher_lines l
                WHERE l.voucher_id IN @ids
                ORDER BY l.voucher_id, l.sort_order;
                """,
                new { ids },
                cancellationToken: ct));

        return BuildEntries(vouchers, lines);
    }

    private static List<DaybookEntry> BuildEntries(
        List<VoucherRow> vouchers,
        IEnumerable<LineRow> lines)
    {
        var linesByVoucher = lines
            .GroupBy(line => line.voucher_id)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<VoucherLine>)group.Select(ToLine).ToList());

        var entries = new List<DaybookEntry>(vouchers.Count);
        foreach (var voucher in vouchers)
        {
            var voucherLines = linesByVoucher.GetValueOrDefault(
                voucher.id,
                Array.Empty<VoucherLine>());

            long debit = 0;
            long credit = 0;
            foreach (var line in voucherLines)
            {
                if (line.AmountMinor < 0)
                    debit += -line.AmountMinor;
                else
                    credit += line.AmountMinor;
            }

            entries.Add(new DaybookEntry(
                Guid.ParseExact(voucher.id, "N"),
                Enum.Parse<VoucherType>(voucher.type),
                voucher.number,
                DateOnly.ParseExact(voucher.date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                voucher.narration,
                voucher.reference,
                debit,
                credit,
                voucherLines));
        }

        return entries;
    }

    private static VoucherLine ToLine(LineRow row) => new(
        Guid.ParseExact(row.id, "N"),
        Guid.ParseExact(row.voucher_id, "N"),
        Guid.ParseExact(row.account_id, "N"),
        row.amount_minor,
        row.memo,
        (int)row.sort_order,
        row.currency_code,
        row.fx_rate,
        row.fx_amount_minor,
        row.fx_scale is null ? null : (int)row.fx_scale);

    private static bool Matches(string? value, string term) =>
        value is not null && value.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static string Date(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record VoucherRow(
        string id,
        string type,
        string number,
        string date,
        string? narration,
        string? reference);

    private sealed record LineRow(
        string id,
        string voucher_id,
        string account_id,
        long amount_minor,
        string? memo,
        long sort_order,
        string? currency_code,
        string? fx_rate,
        long? fx_amount_minor,
        long? fx_scale);
}
