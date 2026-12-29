using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TheBook.Core.Audit;

namespace TheBook.Data.Audit;

/// <summary>The outcome of attempting to add an audit note.</summary>
public sealed record AuditNoteAddResult(bool Success, AuditNote? Note, IReadOnlyList<string> Errors);

/// <summary>
/// Creates immutable audit notes. Numbering is <c>ATT-YYYY-####</c> per note-date
/// year via <see cref="AuditNoteNumber.Next"/>, independent of voucher sequences.
/// A note is validated by <see cref="AuditNoteValidator"/> and inserted together
/// with its <c>audit_note_added</c> event in one transaction. Notes never touch
/// vouchers, voucher lines, or number sequences.
/// </summary>
public sealed class AuditNoteService(BookSession session)
{
    public async Task<AuditNoteAddResult> AddAsync(
        DateOnly date,
        Guid? accountId,
        Guid? voucherId,
        Guid? flowRunId,
        AuditReason reason,
        string? narrative,
        CancellationToken ct = default)
    {
        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            var notes = new AuditNoteRepository(session);
            var existingNumbers = await notes.GetNumbersAsync(tx, ct);
            var number = AuditNoteNumber.Next(existingNumbers, date.Year);
            var note = new AuditNote(
                Guid.NewGuid(),
                number,
                date,
                accountId,
                voucherId,
                flowRunId,
                reason,
                narrative ?? string.Empty,
                DateTimeOffset.UtcNow);

            var validation = AuditNoteValidator.Validate(note);
            if (!validation.IsValid)
            {
                await RollbackAsync(tx);
                return new AuditNoteAddResult(false, null, validation.Errors);
            }

            await notes.InsertAsync(note, tx, ct);
            await new AuditEventRepository(session).AppendAsync(
                AuditEventTypes.AuditNoteAdded,
                AuditEntityTypes.AuditNote,
                Key(note.Id),
                $"Added audit note {note.Number}",
                DetailsJson(note),
                tx,
                ct);
            await tx.CommitAsync(ct);
            return new AuditNoteAddResult(true, note, []);
        }
        catch (SqliteException ex)
        {
            await RollbackAsync(tx);
            return new AuditNoteAddResult(
                false,
                null,
                [$"A database error prevented saving the audit note: {ex.Message}"]);
        }
        catch
        {
            await RollbackAsync(tx);
            throw;
        }
    }

    private static string DetailsJson(AuditNote note) =>
        JsonSerializer.Serialize(new
        {
            noteId = Key(note.Id),
            number = note.Number,
            date = note.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = AuditReasonCodes.Code(note.Reason),
            accountId = note.AccountId?.ToString("N", CultureInfo.InvariantCulture),
            voucherId = note.VoucherId?.ToString("N", CultureInfo.InvariantCulture),
            flowRunId = note.FlowRunId?.ToString("N", CultureInfo.InvariantCulture),
        });

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static async Task RollbackAsync(SqliteTransaction tx)
    {
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            // The transaction was already completed; there is nothing left to undo.
        }
    }
}
