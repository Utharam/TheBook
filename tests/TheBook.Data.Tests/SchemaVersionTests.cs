using Dapper;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Data.Audit;
using TheBook.Data.Exceptions;

namespace TheBook.Data.Tests;

public sealed class SchemaVersionTests : BookTest
{
    [Fact]
    public async Task Newer_schema_is_refused()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            session.Connection.Execute("PRAGMA user_version = 999");
        }

        await Assert.ThrowsAsync<BookVersionException>(() => BookSession.OpenAsync(path));
    }

    [Fact]
    public async Task Open_upgrades_version_1_book_to_version_2_without_data_loss()
    {
        var path = TempBook();
        var settings = Settings();
        Guid cashId;
        Guid voucherId;
        var voucherNumber = string.Empty;
        await using (var session = await BookSession.CreateAsync(path, settings))
        {
            var accounts = new AccountRepository(session);
            cashId = (await accounts.InsertAsync(new Account(
                Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
            var salesId = (await accounts.InsertAsync(new Account(
                Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;

            var posted = await new PostingService(session).PostManualAsync(new VoucherDraft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 2),
                "Existing v1 voucher",
                "INV-1",
                [
                    new VoucherLineDraft(cashId, -1000, null),
                    new VoucherLineDraft(salesId, 1000, null),
                ]));
            Assert.True(posted.Success, string.Join(" ", posted.Errors));
            voucherId = posted.Voucher!.Id;
            voucherNumber = posted.Voucher.Number;

            // Shape the file exactly like a version-1 book: only the initial schema
            // and version-1 migration record remain, with the voucher data untouched.
            session.Connection.Execute(
                """
                DROP TABLE audit_notes;
                DROP TABLE audit_events;
                DELETE FROM schema_migrations WHERE version = 2;
                PRAGMA user_version = 1;
                """);
            Assert.Equal(1, session.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        }

        await using var upgraded = await BookSession.OpenAsync(path);

        Assert.Equal(2, upgraded.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        Assert.Equal([1, 2], upgraded.Connection.Query<int>(
            "SELECT version FROM schema_migrations ORDER BY version;").ToList());
        Assert.Equal("Test Books", upgraded.Settings.Name);
        Assert.Equal(settings.BooksStartDate, upgraded.Settings.BooksStartDate);

        var accountsAfter = await new AccountRepository(upgraded).GetAllAsync();
        Assert.Equal(["1000", "4000"], accountsAfter.Select(account => account.Code).ToList());

        var voucher = await new VoucherRepository(upgraded).GetAsync(voucherId);
        Assert.NotNull(voucher);
        Assert.Equal(voucherNumber, voucher!.Number);
        Assert.Equal(new DateOnly(2026, 4, 2), voucher.Date);
        Assert.Equal(2, voucher.Lines.Count);
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));

        var tables = upgraded.Connection.Query<string>(
            "SELECT name FROM sqlite_master WHERE type='table';").ToList();
        Assert.Contains("audit_notes", tables);
        Assert.Contains("audit_events", tables);

        var note = await new AuditNoteService(upgraded).AddAsync(
            new DateOnly(2026, 4, 5),
            cashId,
            voucherId,
            null,
            AuditReason.BalanceVerified,
            "Balance verified after upgrade");
        Assert.True(note.Success, string.Join(" ", note.Errors));
        Assert.Equal("ATT-2026-0001", note.Note!.Number);

        var events = await new AuditEventRepository(upgraded).GetRecentAsync();
        Assert.Contains(events, auditEvent => auditEvent.EventType == AuditEventTypes.AuditNoteAdded);
    }

    [Fact]
    public async Task Open_refuses_unsupported_version_zero_book()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            session.Connection.Execute("PRAGMA user_version = 0;");
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookSession.OpenAsync(path));
        Assert.Contains("unsupported schema version 0", exception.Message, StringComparison.Ordinal);
    }
}
