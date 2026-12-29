using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Core.Bills;

namespace TheBook.Data;

/// <summary>
/// A bill header enriched with account metadata and its derived open balance.
/// Negative amounts are debits; positive amounts are credits (matching
/// <see cref="BalanceSide"/>). There is no mutable balance column: the balance
/// is always derived from posted <c>bill_allocations</c> rows on or before the
/// requested as-of date.
/// </summary>
public sealed record BillSummary(
    Guid Id,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    AccountType AccountType,
    string BillNumber,
    DateOnly BillDate,
    DateOnly? DueDate,
    long OriginalAmountMinor,
    long OpenBalanceMinor,
    long SettledAmountMinor,
    Guid? CreatedByLineId,
    DateTimeOffset CreatedAt)
{
    /// <summary>True when the derived open balance is zero.</summary>
    public bool IsSettled => OpenBalanceMinor == 0;
}

/// <summary>
/// One posted allocation row joined with its voucher and voucher line identifiers.
/// </summary>
public sealed record BillSettlement(
    Guid Id,
    Guid VoucherId,
    string VoucherNumber,
    DateOnly VoucherDate,
    Guid VoucherLineId,
    BillAllocationType Type,
    long AmountMinor);

/// <summary>
/// Read-only queries for bills and bill allocations. Open balances are derived
/// as <c>SUM(bill_allocations.amount_minor)</c> joined to voucher dates, so
/// historical as-of queries are exact and posted rows remain append-only.
/// Passing a null as-of date considers all posted allocations.
/// </summary>
public sealed class BillRepository(BookSession session)
{
    private const string BillSelect =
        """
        SELECT b.id AS id,
               b.account_id AS account_id,
               a.code AS account_code,
               a.name AS account_name,
               a.type AS account_type,
               b.bill_number AS bill_number,
               b.bill_date AS bill_date,
               b.due_date AS due_date,
               b.original_amount_minor AS original_amount_minor,
               b.created_by_line_id AS created_by_line_id,
               b.created_at AS created_at
        FROM bills b
        INNER JOIN accounts a ON a.id = b.account_id
        """;

    /// <summary>
    /// Lists bills ordered by account code/name, bill date, bill number, and id.
    /// When <paramref name="includeSettled"/> is false, bills whose derived open
    /// balance is zero as of <paramref name="asOf"/> are omitted.
    /// </summary>
    public async Task<IReadOnlyList<BillSummary>> GetBillsAsync(
        Guid? accountId = null,
        bool includeSettled = false,
        DateOnly? asOf = null,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<BillRow>(
            new CommandDefinition(
                $"""
                {BillSelect}
                WHERE (@accountId IS NULL OR b.account_id = @accountId)
                ORDER BY a.code COLLATE NOCASE, a.name COLLATE NOCASE,
                         b.bill_date, b.bill_number COLLATE NOCASE, b.id;
                """,
                new { accountId = NullKey(accountId) },
                tx,
                cancellationToken: ct));

        var openByBill = await GetOpenBalancesAsync(
            asOf, billId: null, rows.Select(row => row.id), tx, ct);
        var summaries = new List<BillSummary>();
        foreach (var row in rows)
        {
            var open = openByBill.GetValueOrDefault(row.id);
            if (!includeSettled && open == 0)
            {
                continue;
            }

            summaries.Add(row.ToSummary(open));
        }

        return summaries;
    }

    /// <summary>Returns a single bill with account metadata and derived open balance, or null.</summary>
    public async Task<BillSummary?> GetBillAsync(
        Guid id,
        DateOnly? asOf = null,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var key = Key(id);
        var row = await session.Connection.QuerySingleOrDefaultAsync<BillRow>(
            new CommandDefinition(
                $"""
                {BillSelect}
                WHERE b.id = @id;
                """,
                new { id = key },
                tx,
                cancellationToken: ct));
        if (row is null)
        {
            return null;
        }

        var openByBill = await GetOpenBalancesAsync(asOf, key, [key], tx, ct);
        return row.ToSummary(openByBill.GetValueOrDefault(key));
    }

    /// <summary>
    /// Loads every bill for an account as validation references keyed by bill id,
    /// including fully settled bills (with an open balance of zero) so duplicate
    /// bill numbers and settled-bill references are caught.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, BillRef>> GetBillRefsAsync(
        Guid accountId,
        DateOnly? asOf = null,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var bills = await GetBillsAsync(
            accountId, includeSettled: true, asOf: asOf, tx: tx, ct: ct);
        return bills.ToDictionary(
            bill => bill.Id,
            bill => new BillRef(bill.Id, bill.AccountId, bill.BillNumber, bill.OpenBalanceMinor));
    }

    /// <summary>
    /// Loads every bill across all accounts as validation references keyed by bill id.
    /// Used by posting validation for drafts that can touch multiple accounts.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, BillRef>> GetAllRefsAsync(
        DateOnly? asOf = null,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var bills = await GetBillsAsync(
            accountId: null, includeSettled: true, asOf: asOf, tx: tx, ct: ct);
        return bills.ToDictionary(
            bill => bill.Id,
            bill => new BillRef(bill.Id, bill.AccountId, bill.BillNumber, bill.OpenBalanceMinor));
    }

    /// <summary>Returns bills for an account with a non-zero open balance as of a date.</summary>
    public async Task<IReadOnlyList<BillSummary>> GetOpenBillsAsync(
        Guid accountId,
        DateOnly asOf,
        SqliteTransaction? tx = null,
        CancellationToken ct = default) =>
        await GetBillsAsync(
            accountId, includeSettled: false, asOf: asOf, tx: tx, ct: ct);

    /// <summary>
    /// Returns all posted bill allocations for one voucher in voucher line order,
    /// allocation sort order, and allocation id order.
    /// </summary>
    public async Task<IReadOnlyList<BillAllocationEntry>> GetBillAllocationsAsync(
        Guid voucherId,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<AllocationEntryRow>(
            new CommandDefinition(
                """
                SELECT ba.id AS id,
                       ba.voucher_line_id AS voucher_line_id,
                       l.account_id AS account_id,
                       v.date AS voucher_date,
                       ba.allocation_type AS allocation_type,
                       ba.amount_minor AS amount_minor,
                       ba.bill_id AS bill_id
                FROM bill_allocations ba
                INNER JOIN voucher_lines l ON l.id = ba.voucher_line_id
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE v.id = @voucherId
                ORDER BY l.sort_order, ba.sort_order, ba.id;
                """,
                new { voucherId = Key(voucherId) },
                tx,
                cancellationToken: ct));

        return rows.Select(row => row.ToEntry()).ToList();
    }

    /// <summary>
    /// Returns posted bill allocation entries (with voucher date and line account)
    /// across the book, optionally narrowed by account and as-of date. Allocations
    /// dated after <paramref name="asOf"/> are excluded; null includes all dates.
    /// </summary>
    public async Task<IReadOnlyList<BillAllocationEntry>> GetAllocationEntriesAsync(
        Guid? accountId = null,
        DateOnly? asOf = null,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<AllocationEntryRow>(
            new CommandDefinition(
                """
                SELECT ba.id AS id,
                       ba.voucher_line_id AS voucher_line_id,
                       l.account_id AS account_id,
                       v.date AS voucher_date,
                       ba.allocation_type AS allocation_type,
                       ba.amount_minor AS amount_minor,
                       ba.bill_id AS bill_id
                FROM bill_allocations ba
                INNER JOIN voucher_lines l ON l.id = ba.voucher_line_id
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE (@accountId IS NULL OR l.account_id = @accountId)
                  AND (@asOf IS NULL OR v.date <= @asOf)
                ORDER BY v.date, v.created_at, v.number,
                         l.sort_order, ba.sort_order, ba.id;
                """,
                new
                {
                    accountId = NullKey(accountId),
                    asOf = DateText(asOf),
                },
                tx,
                cancellationToken: ct));

        return rows.Select(row => row.ToEntry()).ToList();
    }

    /// <summary>
    /// Returns the active <c>AgainstRef</c> settlement rows (and mirrored reversal rows)
    /// posted against a bill, ordered by voucher date and number.
    /// </summary>
    public async Task<IReadOnlyList<BillSettlement>> GetBillSettlementsAsync(
        Guid billId,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<SettlementRow>(
            new CommandDefinition(
                """
                SELECT ba.id AS id,
                       v.id AS voucher_id,
                       v.number AS voucher_number,
                       v.date AS voucher_date,
                       ba.voucher_line_id AS voucher_line_id,
                       ba.allocation_type AS allocation_type,
                       ba.amount_minor AS amount_minor
                FROM bill_allocations ba
                INNER JOIN voucher_lines l ON l.id = ba.voucher_line_id
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE ba.bill_id = @billId
                  AND ba.allocation_type = 'AgainstRef'
                ORDER BY v.date, v.number, ba.id;
                """,
                new { billId = Key(billId) },
                tx,
                cancellationToken: ct));

        return rows
            .Select(row => new BillSettlement(
                Guid.ParseExact(row.id, "N"),
                Guid.ParseExact(row.voucher_id, "N"),
                row.voucher_number,
                DateOnly.ParseExact(row.voucher_date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Guid.ParseExact(row.voucher_line_id, "N"),
                BillAllocationTypeCodes.ParseCode(row.allocation_type),
                row.amount_minor))
            .ToList();
    }

    /// <summary>True when the account already has a bill with this number (case-insensitive).</summary>
    public async Task<bool> BillNumberExistsAsync(
        Guid accountId,
        string billNumber,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var count = await session.Connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                """
                SELECT COUNT(*) FROM bills
                WHERE account_id = @accountId
                  AND bill_number COLLATE NOCASE = @billNumber COLLATE NOCASE;
                """,
                new
                {
                    accountId = Key(accountId),
                    billNumber = billNumber.Trim(),
                },
                tx,
                cancellationToken: ct));
        return count > 0;
    }

    /// <summary>Inserts a bill header row. Used by posting inside the caller's transaction.</summary>
    public async Task InsertBillAsync(
        Guid id,
        Guid accountId,
        string billNumber,
        DateOnly billDate,
        DateOnly? dueDate,
        long originalAmountMinor,
        Guid? createdByLineId,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO bills (
                    id, account_id, bill_number, bill_date, due_date,
                    original_amount_minor, created_by_line_id, created_at)
                VALUES (
                    @id, @accountId, @billNumber, @billDate, @dueDate,
                    @originalAmountMinor, @createdByLineId, @createdAt);
                """,
                new
                {
                    id = Key(id),
                    accountId = Key(accountId),
                    billNumber = billNumber.Trim(),
                    billDate = DateText(billDate),
                    dueDate = DateText(dueDate),
                    originalAmountMinor,
                    createdByLineId = NullKey(createdByLineId),
                    createdAt = Timestamp(),
                },
                tx,
                cancellationToken: ct));
    }

    /// <summary>
    /// Returns each account's ledger closing balance (sum of posted voucher-line
    /// amounts on or before <paramref name="asOf"/>) keyed by account id. Used by
    /// bill reporting to surface unallocated ledger movement on bill-wise accounts
    /// so the report still ties out to the ledger after Bill-wise was disabled or
    /// turned on for an account with existing history.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, long>> GetLedgerClosingsAsync(
        DateOnly asOf,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var totals = new Dictionary<Guid, Int128>();
        await using var command = session.Connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText =
            """
            SELECT vl.account_id AS account_id, vl.amount_minor AS amount_minor
            FROM voucher_lines vl
            INNER JOIN vouchers v ON v.id = vl.voucher_id
            WHERE v.date <= @asOf;
            """;
        command.Parameters.AddWithValue("@asOf", DateText(asOf));
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (reader.IsDBNull(0) || reader.IsDBNull(1))
            {
                continue;
            }

            var accountId = Guid.ParseExact(reader.GetString(0), "N");
            totals[accountId] = totals.GetValueOrDefault(accountId) + reader.GetInt64(1);
        }

        var result = new Dictionary<Guid, long>(totals.Count);
        foreach (var (accountId, total) in totals)
        {
            result[accountId] = checked((long)total);
        }

        return result;
    }

    private async Task<Dictionary<string, long>> GetOpenBalancesAsync(
        DateOnly? asOf,
        string? billId,
        IEnumerable<string> billIds,
        SqliteTransaction? tx,
        CancellationToken ct)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        var ids = billIds.ToList();
        if (ids.Count == 0)
        {
            return result;
        }

        // Aggregate into a simple reader: SQLite reports expression columns
        // without a declared type, so read the 64-bit total directly.
        var idSet = new HashSet<string>(ids, StringComparer.Ordinal);
        await using var command = session.Connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText =
            """
            SELECT ba.bill_id AS bill_id, COALESCE(SUM(ba.amount_minor), 0) AS total
            FROM bill_allocations ba
            INNER JOIN voucher_lines vl ON vl.id = ba.voucher_line_id
            INNER JOIN vouchers v ON v.id = vl.voucher_id
            WHERE ba.bill_id IS NOT NULL
              AND (@asOf IS NULL OR v.date <= @asOf)
              AND (@billId IS NULL OR ba.bill_id = @billId)
            GROUP BY ba.bill_id;
            """;
        command.Parameters.AddWithValue("@asOf", (object?)DateText(asOf) ?? DBNull.Value);
        command.Parameters.AddWithValue("@billId", (object?)billId ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (reader.IsDBNull(0))
            {
                continue;
            }

            var key = reader.GetString(0);
            if (!idSet.Contains(key))
            {
                continue;
            }

            result[key] = reader.IsDBNull(1) ? 0 : reader.GetInt64(1);
        }

        return result;
    }

    private sealed record BillRow(
        string id,
        string account_id,
        string account_code,
        string account_name,
        string account_type,
        string bill_number,
        string bill_date,
        string? due_date,
        long original_amount_minor,
        string? created_by_line_id,
        string created_at)
    {
        public BillSummary ToSummary(long openBalanceMinor)
        {
            var open = openBalanceMinor;
            return new BillSummary(
                Guid.ParseExact(id, "N"),
                Guid.ParseExact(account_id, "N"),
                account_code,
                account_name,
                Enum.Parse<AccountType>(account_type),
                bill_number,
                DateOnly.ParseExact(bill_date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                due_date is null
                    ? null
                    : DateOnly.ParseExact(due_date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                original_amount_minor,
                open,
                checked(open - original_amount_minor),
                created_by_line_id is null
                    ? null
                    : Guid.ParseExact(created_by_line_id, "N"),
                DateTimeOffset.Parse(
                    created_at,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind));
        }
    }

    private sealed record AllocationEntryRow(
        string id,
        string voucher_line_id,
        string account_id,
        string voucher_date,
        string allocation_type,
        long amount_minor,
        string? bill_id)
    {
        public BillAllocationEntry ToEntry() => new(
            Guid.ParseExact(id, "N"),
            Guid.ParseExact(voucher_line_id, "N"),
            Guid.ParseExact(account_id, "N"),
            DateOnly.ParseExact(voucher_date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            BillAllocationTypeCodes.ParseCode(allocation_type),
            amount_minor,
            bill_id is null ? null : Guid.ParseExact(bill_id, "N"));
    }

    private sealed record SettlementRow(
        string id,
        string voucher_id,
        string voucher_number,
        string voucher_date,
        string voucher_line_id,
        string allocation_type,
        long amount_minor);

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static string? NullKey(Guid? id) =>
        id?.ToString("N", CultureInfo.InvariantCulture);

    private static string? DateText(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
}
