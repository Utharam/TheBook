using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Data.Audit;

namespace TheBook.Data.Tests;

public sealed class AuditNoteTests : BookTest
{
    [Fact]
    public async Task Add_creates_numbered_note_and_event_without_ledger_impact()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var result = await new AuditNoteService(session).AddAsync(
            new DateOnly(2026, 4, 5),
            null,
            null,
            null,
            AuditReason.BalanceVerified,
            "Checked bank reconciliation");

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var note = result.Note!;
        Assert.NotEqual(Guid.Empty, note.Id);
        Assert.Equal("ATT-2026-0001", note.Number);
        Assert.Equal(new DateOnly(2026, 4, 5), note.Date);
        Assert.Null(note.AccountId);
        Assert.Null(note.VoucherId);
        Assert.Null(note.FlowRunId);
        Assert.Equal(AuditReason.BalanceVerified, note.Reason);
        Assert.Equal("Checked bank reconciliation", note.Narrative);
        Assert.NotEqual(default, note.CreatedAt);

        var stored = await new AuditNoteRepository(session).GetAsync(note.Id);
        Assert.NotNull(stored);
        Assert.Equal(note, stored);

        var events = await new AuditEventRepository(session).GetForEntityAsync(
            AuditEntityTypes.AuditNote, note.Id);
        var added = Assert.Single(events);
        Assert.Equal(AuditEventTypes.AuditNoteAdded, added.EventType);
        Assert.Equal(AuditEntityTypes.AuditNote, added.EntityType);
        Assert.Equal(note.Id.ToString("N"), added.EntityId);
        Assert.Contains("ATT-2026-0001", added.Summary, StringComparison.Ordinal);
        Assert.NotNull(added.DetailsJson);
        using var details = JsonDocument.Parse(added.DetailsJson!);
        Assert.Equal("balance_verified", details.RootElement.GetProperty("reason").GetString());
        Assert.Equal("ATT-2026-0001", details.RootElement.GetProperty("number").GetString());

        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM number_sequences;"));
    }

    [Fact]
    public async Task Numbers_are_sequential_per_note_date_year()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var service = new AuditNoteService(session);

        async Task<string> AddAsync(int year, int month, int day)
        {
            var result = await service.AddAsync(
                new DateOnly(year, month, day),
                null,
                null,
                null,
                AuditReason.Other,
                $"Note {year}-{month}-{day}");
            Assert.True(result.Success, string.Join(" ", result.Errors));
            return result.Note!.Number;
        }

        Assert.Equal("ATT-2026-0001", await AddAsync(2026, 4, 5));
        Assert.Equal("ATT-2026-0002", await AddAsync(2026, 12, 31));
        Assert.Equal("ATT-2025-0001", await AddAsync(2025, 6, 1));
        Assert.Equal("ATT-2026-0003", await AddAsync(2026, 1, 2));
        Assert.Equal("ATT-2025-0002", await AddAsync(2025, 7, 7));
    }

    [Fact]
    public async Task Invalid_notes_are_rejected_without_writing_note_or_event()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var service = new AuditNoteService(session);

        var blank = await service.AddAsync(
            new DateOnly(2026, 4, 5), null, null, null, AuditReason.Other, "   ");
        Assert.False(blank.Success);
        Assert.Null(blank.Note);
        Assert.Contains("Audit note narrative is required.", blank.Errors);

        var untrimmed = await service.AddAsync(
            new DateOnly(2026, 4, 5), null, null, null, AuditReason.Other, " padded ");
        Assert.False(untrimmed.Success);
        Assert.Contains("Audit note narrative must not have leading or trailing whitespace.", untrimmed.Errors);

        var badReason = await service.AddAsync(
            new DateOnly(2026, 4, 5), null, null, null, (AuditReason)99, "Unknown reason");
        Assert.False(badReason.Success);
        Assert.Contains("Unknown audit reason.", badReason.Errors);

        var emptyAccount = await service.AddAsync(
            new DateOnly(2026, 4, 5), Guid.Empty, null, null, AuditReason.Other, "Empty account");
        Assert.False(emptyAccount.Success);
        Assert.Contains("Audit note account id must not be empty.", emptyAccount.Errors);

        var missingDate = await service.AddAsync(
            default, null, null, null, AuditReason.Other, "Missing date");
        Assert.False(missingDate.Success);
        Assert.Contains("Audit note date is required.", missingDate.Errors);

        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_notes;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));

        // Failed attempts never consume a number.
        var valid = await service.AddAsync(
            new DateOnly(2026, 4, 5), null, null, null, AuditReason.Other, "Valid note");
        Assert.True(valid.Success);
        Assert.Equal("ATT-2026-0001", valid.Note!.Number);
    }

    [Fact]
    public async Task Missing_referenced_account_or_voucher_is_refused_without_writing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var service = new AuditNoteService(session);

        var missingAccount = await service.AddAsync(
            new DateOnly(2026, 4, 5),
            Guid.NewGuid(),
            null,
            null,
            AuditReason.Other,
            "No such account");
        Assert.False(missingAccount.Success);
        Assert.NotEmpty(missingAccount.Errors);

        var missingVoucher = await service.AddAsync(
            new DateOnly(2026, 4, 5),
            null,
            Guid.NewGuid(),
            null,
            AuditReason.Other,
            "No such voucher");
        Assert.False(missingVoucher.Success);
        Assert.NotEmpty(missingVoucher.Errors);

        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_notes;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Lists_by_account_by_voucher_recent_all_and_by_id()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var accounts = new AccountRepository(session);
        var cashId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var salesId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;

        var posted = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Sale",
            null,
            [
                new VoucherLineDraft(cashId, -1000, null),
                new VoucherLineDraft(salesId, 1000, null),
            ]));
        Assert.True(posted.Success);
        var voucher = posted.Voucher!;
        var sequenceBefore = session.Connection.ExecuteScalar<int>(
            "SELECT next_value FROM number_sequences WHERE prefix = 'JV';");

        var service = new AuditNoteService(session);
        async Task<AuditNote> AddAsync(
            DateOnly date, Guid? accountId, Guid? voucherId, string narrative)
        {
            var result = await service.AddAsync(
                date, accountId, voucherId, null, AuditReason.Other, narrative);
            Assert.True(result.Success, string.Join(" ", result.Errors));
            return result.Note!;
        }

        var note1 = await AddAsync(new DateOnly(2026, 4, 5), cashId, voucher.Id, "Cash and voucher");
        var note2 = await AddAsync(new DateOnly(2026, 4, 6), salesId, null, "Sales only");
        var note3 = await AddAsync(new DateOnly(2026, 4, 4), null, null, "General");
        var note4 = await AddAsync(new DateOnly(2026, 4, 7), cashId, null, "Cash only");

        var notes = new AuditNoteRepository(session);
        Assert.Equal(note1, await notes.GetAsync(note1.Id));
        Assert.Null(await notes.GetAsync(Guid.NewGuid()));

        Assert.Equal(
            [note4.Id, note1.Id],
            (await notes.GetByAccountAsync(cashId)).Select(note => note.Id).ToList());
        Assert.Equal(
            [note1.Id],
            (await notes.GetByVoucherAsync(voucher.Id)).Select(note => note.Id).ToList());
        Assert.Empty(await notes.GetByVoucherAsync(Guid.NewGuid()));
        Assert.Equal(
            [note4.Id, note2.Id, note1.Id, note3.Id],
            (await notes.GetAllAsync()).Select(note => note.Id).ToList());
        Assert.Equal(
            [note4.Id, note2.Id],
            (await notes.GetRecentAsync(2)).Select(note => note.Id).ToList());
        Assert.Empty(await notes.GetRecentAsync(0));

        Assert.Equal(sequenceBefore, session.Connection.ExecuteScalar<int>(
            "SELECT next_value FROM number_sequences WHERE prefix = 'JV';"));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;"));
    }

    [Fact]
    public async Task Database_blocks_updating_or_deleting_notes_and_events()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var result = await new AuditNoteService(session).AddAsync(
            new DateOnly(2026, 4, 5),
            null,
            null,
            null,
            AuditReason.ClosingCheck,
            "Month-end check");
        Assert.True(result.Success);

        await Assert.ThrowsAsync<SqliteException>(() =>
            session.Connection.ExecuteAsync("UPDATE audit_notes SET narrative = 'tampered';"));
        await Assert.ThrowsAsync<SqliteException>(() =>
            session.Connection.ExecuteAsync("DELETE FROM audit_notes;"));
        await Assert.ThrowsAsync<SqliteException>(() =>
            session.Connection.ExecuteAsync("UPDATE audit_events SET summary = 'tampered';"));
        await Assert.ThrowsAsync<SqliteException>(() =>
            session.Connection.ExecuteAsync("DELETE FROM audit_events;"));

        var stored = await new AuditNoteRepository(session).GetAsync(result.Note!.Id);
        Assert.Equal("Month-end check", stored!.Narrative);
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Add_throws_when_the_years_sequence_is_exhausted()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await session.Connection.ExecuteAsync(
            """
            INSERT INTO audit_notes (
                id, number, date, account_id, voucher_id, flow_run_id,
                reason, narrative, created_at)
            VALUES (
                @id, 'ATT-2026-9999', '2026-01-01', NULL, NULL, NULL,
                'other', 'Last number', '2026-01-01T00:00:00.0000000+00:00');
            """,
            new { id = Guid.NewGuid().ToString("N") });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AuditNoteService(session).AddAsync(
                new DateOnly(2026, 4, 5),
                null,
                null,
                null,
                AuditReason.Other,
                "Overflow"));
        Assert.Contains("exhausted", exception.Message, StringComparison.Ordinal);
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_notes;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }
}
