using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core.Audit;

namespace TheBook.Data.Audit;

/// <summary>
/// Read-only queries and low-level inserts for <c>audit_notes</c>. New notes are
/// created through <see cref="AuditNoteService"/>, which validates, numbers, and
/// records the matching audit event in one transaction. There is deliberately no
/// update or delete method: notes are append-only.
/// </summary>
public sealed class AuditNoteRepository(BookSession session)
{
    public async Task<AuditNote?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<NoteRow>(
            new CommandDefinition(
                """
                SELECT id, number, date, account_id, voucher_id, flow_run_id,
                       reason, narrative, created_at
                FROM audit_notes
                WHERE id = @id;
                """,
                new { id = Key(id) },
                cancellationToken: ct));

        return row?.ToNote();
    }

    /// <summary>Notes linked to an account, newest note date first.</summary>
    public async Task<IReadOnlyList<AuditNote>> GetByAccountAsync(
        Guid accountId,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<NoteRow>(
            new CommandDefinition(
                """
                SELECT id, number, date, account_id, voucher_id, flow_run_id,
                       reason, narrative, created_at
                FROM audit_notes
                WHERE account_id = @accountId
                ORDER BY date DESC, created_at DESC, number DESC;
                """,
                new { accountId = Key(accountId) },
                cancellationToken: ct));

        return rows.Select(row => row.ToNote()).ToList();
    }

    /// <summary>Notes linked to a voucher, newest note date first.</summary>
    public async Task<IReadOnlyList<AuditNote>> GetByVoucherAsync(
        Guid voucherId,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<NoteRow>(
            new CommandDefinition(
                """
                SELECT id, number, date, account_id, voucher_id, flow_run_id,
                       reason, narrative, created_at
                FROM audit_notes
                WHERE voucher_id = @voucherId
                ORDER BY date DESC, created_at DESC, number DESC;
                """,
                new { voucherId = Key(voucherId) },
                cancellationToken: ct));

        return rows.Select(row => row.ToNote()).ToList();
    }

    /// <summary>
    /// Returns the most recent notes, newest note date first. A non-positive limit
    /// returns an empty list.
    /// </summary>
    public async Task<IReadOnlyList<AuditNote>> GetRecentAsync(
        int limit = 50,
        CancellationToken ct = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        var rows = await session.Connection.QueryAsync<NoteRow>(
            new CommandDefinition(
                """
                SELECT id, number, date, account_id, voucher_id, flow_run_id,
                       reason, narrative, created_at
                FROM audit_notes
                ORDER BY date DESC, created_at DESC, number DESC
                LIMIT @limit;
                """,
                new { limit },
                cancellationToken: ct));

        return rows.Select(row => row.ToNote()).ToList();
    }

    /// <summary>Returns every note, newest note date first.</summary>
    public async Task<IReadOnlyList<AuditNote>> GetAllAsync(CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<NoteRow>(
            new CommandDefinition(
                """
                SELECT id, number, date, account_id, voucher_id, flow_run_id,
                       reason, narrative, created_at
                FROM audit_notes
                ORDER BY date DESC, created_at DESC, number DESC;
                """,
                cancellationToken: ct));

        return rows.Select(row => row.ToNote()).ToList();
    }

    internal async Task<IReadOnlyList<string>> GetNumbersAsync(
        SqliteTransaction tx,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);

        var numbers = await session.Connection.QueryAsync<string>(
            new CommandDefinition(
                "SELECT number FROM audit_notes ORDER BY number;",
                transaction: tx,
                cancellationToken: ct));
        return numbers.ToList();
    }

    internal async Task InsertAsync(
        AuditNote note,
        SqliteTransaction tx,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(tx);

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO audit_notes (
                    id, number, date, account_id, voucher_id, flow_run_id,
                    reason, narrative, created_at)
                VALUES (
                    @id, @number, @date, @accountId, @voucherId, @flowRunId,
                    @reason, @narrative, @createdAt);
                """,
                new
                {
                    id = Key(note.Id),
                    number = note.Number,
                    date = note.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    accountId = NullKey(note.AccountId),
                    voucherId = NullKey(note.VoucherId),
                    flowRunId = NullKey(note.FlowRunId),
                    reason = AuditReasonCodes.Code(note.Reason),
                    narrative = note.Narrative,
                    createdAt = note.CreatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                },
                tx,
                cancellationToken: ct));

        if (affected == 0)
        {
            throw new InvalidOperationException($"The audit note {note.Id} could not be inserted.");
        }
    }

    private sealed record NoteRow(
        string id,
        string number,
        string date,
        string? account_id,
        string? voucher_id,
        string? flow_run_id,
        string reason,
        string narrative,
        string created_at)
    {
        public AuditNote ToNote() => new(
            Guid.ParseExact(id, "N"),
            number,
            DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            account_id is null ? null : Guid.ParseExact(account_id, "N"),
            voucher_id is null ? null : Guid.ParseExact(voucher_id, "N"),
            flow_run_id is null ? null : Guid.ParseExact(flow_run_id, "N"),
            AuditReasonCodes.ParseCode(reason),
            narrative,
            DateTimeOffset.Parse(created_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static string? NullKey(Guid? id) =>
        id?.ToString("N", CultureInfo.InvariantCulture);
}
