using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Core.Bills;
using TheBook.Core.CostCentres;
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
    public async Task Open_upgrades_version_1_book_to_current_without_data_loss()
    {
        var path = TempBook();
        var settings = Settings();
        Guid cashId;
        Guid voucherId;
        var voucherNumber = string.Empty;
        await using (var session = await BookSession.CreateAsync(path, settings))
        {
            (cashId, voucherId, voucherNumber) = await SeedBaseVoucherAsync(session);
            await DowngradeToV1Async(session);
            Assert.Equal(1, session.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        }

        await using var upgraded = await BookSession.OpenAsync(path);

        Assert.Equal(6, upgraded.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        Assert.Equal([1, 2, 3, 4, 5, 6], upgraded.Connection.Query<int>(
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
        Assert.All(voucher.Lines, line =>
        {
            Assert.Equal("USD", line.CurrencyCode);
            Assert.Null(line.FxRate);
            Assert.Null(line.FxAmountMinor);
            Assert.Null(line.FxScale);
        });
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));

        var tables = upgraded.Connection.Query<string>(
            "SELECT name FROM sqlite_master WHERE type='table';").ToList();
        Assert.Contains("audit_notes", tables);
        Assert.Contains("audit_events", tables);
        Assert.Contains("book_features", tables);
        Assert.Contains("cost_categories", tables);
        Assert.Contains("cost_centres", tables);
        Assert.Contains("voucher_line_cost_allocations", tables);

        var lineColumns = upgraded.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('voucher_lines') ORDER BY cid;").ToList();
        Assert.Contains("fx_amount_minor", lineColumns);
        Assert.Contains("fx_scale", lineColumns);
        Assert.Equal(0, upgraded.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM voucher_line_cost_allocations;"));
        Assert.Equal(0, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM cost_categories;"));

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
    public async Task Open_upgrades_version_2_book_to_current_without_data_loss()
    {
        var path = TempBook();
        Guid voucherId;
        Guid cashId;
        var voucherNumber = string.Empty;
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            (cashId, voucherId, voucherNumber) = await SeedBaseVoucherAsync(session);
            var note = await new AuditNoteService(session).AddAsync(
                new DateOnly(2026, 4, 4),
                cashId,
                voucherId,
                null,
                AuditReason.BalanceVerified,
                "Existing v2 note");
            Assert.True(note.Success, string.Join(" ", note.Errors));

            await DowngradeToV2Async(session);
            Assert.Equal(2, session.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
            Assert.Equal(0, session.Connection.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='book_features';"));
        }

        await using var upgraded = await BookSession.OpenAsync(path);

        Assert.Equal(6, upgraded.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        Assert.Equal([1, 2, 3, 4, 5, 6], upgraded.Connection.Query<int>(
            "SELECT version FROM schema_migrations ORDER BY version;").ToList());
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_notes;"));
        Assert.Equal(2, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));

        var voucher = await new VoucherRepository(upgraded).GetAsync(voucherId);
        Assert.NotNull(voucher);
        Assert.Equal(voucherNumber, voucher!.Number);
        Assert.Equal(2, voucher.Lines.Count);
        Assert.All(voucher.Lines, line =>
        {
            Assert.Equal("USD", line.CurrencyCode);
            Assert.Null(line.FxRate);
            Assert.Null(line.FxAmountMinor);
            Assert.Null(line.FxScale);
        });

        var features = await new BookFeaturesRepository(upgraded).GetAsync();
        Assert.Equal(BookFeatures.Default, features);

        var lineColumns = upgraded.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('voucher_lines') ORDER BY cid;").ToList();
        Assert.Contains("fx_amount_minor", lineColumns);
        Assert.Contains("fx_scale", lineColumns);
        Assert.Equal(0, upgraded.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM voucher_line_cost_allocations;"));
    }

    [Fact]
    public async Task Open_upgrades_version_3_book_to_version_4_without_data_loss()
    {
        var path = TempBook();
        Guid cashId;
        Guid voucherId;
        var voucherNumber = string.Empty;
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            (cashId, voucherId, voucherNumber) = await SeedBaseVoucherAsync(session);
            await new BookFeaturesRepository(session).SetAsync(
                BookFeatures.Default with { CostCentresEnabled = false, FxEnabled = true });
            var note = await new AuditNoteService(session).AddAsync(
                new DateOnly(2026, 4, 4),
                cashId,
                voucherId,
                null,
                AuditReason.BalanceVerified,
                "Existing v3 note");
            Assert.True(note.Success, string.Join(" ", note.Errors));

            await DowngradeToV3Async(session);
            Assert.Equal(3, session.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
            Assert.Equal(0, session.Connection.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN " +
                "('cost_categories','cost_centres','voucher_line_cost_allocations');"));
        }

        await using var upgraded = await BookSession.OpenAsync(path);

        Assert.Equal(6, upgraded.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        Assert.Equal([1, 2, 3, 4, 5, 6], upgraded.Connection.Query<int>(
            "SELECT version FROM schema_migrations ORDER BY version;").ToList());
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_notes;"));
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));

        var voucher = await new VoucherRepository(upgraded).GetAsync(voucherId);
        Assert.NotNull(voucher);
        Assert.Equal(voucherNumber, voucher!.Number);
        Assert.Equal(2, voucher.Lines.Count);
        Assert.All(voucher.Lines, line => Assert.Null(line.CostAllocations));

        var features = await new BookFeaturesRepository(upgraded).GetAsync();
        Assert.True(features.FxEnabled);
        Assert.False(features.CostCentresEnabled);
        Assert.Equal(0, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM cost_categories;"));

        Assert.Equal(
            "ATT-2026-0001",
            upgraded.Connection.ExecuteScalar<string>("SELECT number FROM audit_notes LIMIT 1;"));
    }

    [Fact]
    public async Task Open_upgrades_version_4_book_to_version_5_preserving_fx_and_cost_centres()
    {
        var path = TempBook();
        Guid costVoucherId;
        Guid fxVoucherId;
        Guid northId;
        string costVoucherNumber;
        string fxVoucherNumber;
        var settings = Settings();

        await using (var session = await BookSession.CreateAsync(path, settings))
        {
            var accounts = new AccountRepository(session);
            var cashId = (await accounts.InsertAsync(new Account(
                Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
            var rentId = (await accounts.InsertAsync(new Account(
                Guid.NewGuid(), null, "5000", "Rent", AccountType.Expense, false, true, null))).Id;
            var salesId = (await accounts.InsertAsync(new Account(
                Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;
            await accounts.InsertAsync(new Account(
                Guid.NewGuid(), null, "1200", "Customers", AccountType.Asset, false, true, null));

            await new BookFeaturesRepository(session).SetAsync(BookFeatures.Default with
            {
                FxEnabled = true,
                CostCentresEnabled = true,
            });

            var centres = new CostCentreRepository(session);
            var categoryId = (await centres.EnsurePrimaryCategoryAsync()).Id;
            northId = (await centres.InsertCentreAsync(
                new CostCentreInfo(Guid.NewGuid(), categoryId, null, "North", "N"))).Value!.Id;

            var posting = new PostingService(session);
            var costPosted = await posting.PostManualAsync(new VoucherDraft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 2),
                "Rent split",
                "CC-1",
                [
                    new VoucherLineDraft(
                        rentId, -1000, null,
                        CostAllocations: [new CostCentreAllocationInput(northId, -1000)]),
                    new VoucherLineDraft(cashId, 1000, null),
                ]));
            Assert.True(costPosted.Success, string.Join(" ", costPosted.Errors));
            costVoucherId = costPosted.Voucher!.Id;
            costVoucherNumber = costPosted.Voucher.Number;

            var fxPosted = await posting.PostManualAsync(new VoucherDraft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 3),
                "Foreign sale",
                "FX-1",
                [
                    new VoucherLineDraft(cashId, -110000, null, "EUR", "1.10", -100000, 2),
                    new VoucherLineDraft(salesId, 110000, null),
                ]));
            Assert.True(fxPosted.Success, string.Join(" ", fxPosted.Errors));
            fxVoucherId = fxPosted.Voucher!.Id;
            fxVoucherNumber = fxPosted.Voucher.Number;

            await DowngradeToV4Async(session);
            Assert.Equal(4, session.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
            Assert.Equal(0, session.Connection.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('bills','bill_allocations');"));
            Assert.DoesNotContain(
                "is_bill_wise",
                session.Connection.Query<string>(
                    "SELECT name FROM pragma_table_info('accounts');").ToList());
        }

        await using var upgraded = await BookSession.OpenAsync(path);

        Assert.Equal(6, upgraded.Connection.ExecuteScalar<long>("PRAGMA user_version;"));
        Assert.Equal([1, 2, 3, 4, 5, 6], upgraded.Connection.Query<int>(
            "SELECT version FROM schema_migrations ORDER BY version;").ToList());

        var costVoucher = await new VoucherRepository(upgraded).GetAsync(costVoucherId);
        Assert.NotNull(costVoucher);
        Assert.Equal(costVoucherNumber, costVoucher!.Number);
        var costAllocations = costVoucher.Lines[0].CostAllocations;
        Assert.NotNull(costAllocations);
        Assert.Equal([(northId, -1000L)], costAllocations!.Select(a => (a.CostCentreId, a.AmountMinor)).ToList());

        var fxVoucher = await new VoucherRepository(upgraded).GetAsync(fxVoucherId);
        Assert.NotNull(fxVoucher);
        Assert.Equal(fxVoucherNumber, fxVoucher!.Number);
        var fxLine = fxVoucher.Lines.Single(line => line.CurrencyCode == "EUR");
        Assert.Equal("1.10", fxLine.FxRate);
        Assert.Equal(-100000, fxLine.FxAmountMinor);
        Assert.Equal(2, fxLine.FxScale);

        var features = await new BookFeaturesRepository(upgraded).GetAsync();
        Assert.True(features.FxEnabled);
        Assert.True(features.CostCentresEnabled);
        Assert.False(features.BillByBillEnabled);

        var customer = (await new AccountRepository(upgraded).GetAllAsync())
            .Single(account => account.Code == "1200");
        Assert.False(customer.IsBillWise);
        Assert.Equal(0, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(0, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));

        // The upgraded schema accepts bill-by-bill data immediately.
        var accountsAfter = new AccountRepository(upgraded);
        await accountsAfter.UpdateAsync(customer with { IsBillWise = true });
        await new BookFeaturesRepository(upgraded).SetAsync(
            features with { BillByBillEnabled = true });
        var sale = await new PostingService(upgraded).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "Credit sale",
            "INV-9",
            [
                new VoucherLineDraft(customer.Id, -5000, null, BillAllocations:
                [
                    new BillAllocationInput(
                        BillAllocationType.NewRef,
                        -5000,
                        NewBillNumber: "INV-9",
                        NewBillDate: new DateOnly(2026, 4, 5)),
                ]),
                new VoucherLineDraft(
                    (await accountsAfter.GetAllAsync()).Single(a => a.Code == "4000").Id,
                    5000,
                    null),
            ]));
        Assert.True(sale.Success, string.Join(" ", sale.Errors));
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(1, upgraded.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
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

    [Fact]
    public async Task Read_only_open_refuses_older_schema_without_upgrading()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            await SeedBaseVoucherAsync(session);
            await DowngradeToV2Async(session);
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookSession.OpenReadOnlyAsync(path));

        Assert.Contains("schema version 2", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            $"requires schema version {MigrationRunner.CurrentVersion}",
            exception.Message,
            StringComparison.Ordinal);

        await using var raw = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ToString());
        await raw.OpenAsync();
        await using var command = raw.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        Assert.Equal(2L, await command.ExecuteScalarAsync());
    }

    private static async Task<(Guid CashId, Guid VoucherId, string VoucherNumber)> SeedBaseVoucherAsync(
        BookSession session)
    {
        var accounts = new AccountRepository(session);
        var cashId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var salesId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;

        var posted = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Existing voucher",
            "INV-1",
            [
                new VoucherLineDraft(cashId, -1000, null),
                new VoucherLineDraft(salesId, 1000, null),
            ]));
        Assert.True(posted.Success, string.Join(" ", posted.Errors));
        return (cashId, posted.Voucher!.Id, posted.Voucher.Number);
    }

    private static async Task DowngradeToV1Async(BookSession session)
    {
        await DowngradeToV2Async(session);
        session.Connection.Execute(
            """
            DROP TABLE audit_notes;
            DROP TABLE audit_events;
            DELETE FROM schema_migrations WHERE version = 2;
            PRAGMA user_version = 1;
            """);
    }

    private static async Task DowngradeToV2Async(BookSession session)
    {
        await DowngradeToV3Async(session);
        session.Connection.Execute(
            """
            DROP TABLE book_features;
            ALTER TABLE voucher_lines RENAME TO voucher_lines_v3;
            CREATE TABLE voucher_lines (
              id TEXT PRIMARY KEY,
              voucher_id TEXT NOT NULL REFERENCES vouchers(id) ON DELETE CASCADE,
              account_id TEXT NOT NULL REFERENCES accounts(id),
              amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0),
              memo TEXT,
              sort_order INTEGER NOT NULL,
              currency_code TEXT,
              fx_rate TEXT
            );
            INSERT INTO voucher_lines (
              id, voucher_id, account_id, amount_minor, memo, sort_order, currency_code, fx_rate)
            SELECT id, voucher_id, account_id, amount_minor, memo, sort_order, currency_code, fx_rate
            FROM voucher_lines_v3;
            DROP TABLE voucher_lines_v3;
            CREATE INDEX ix_voucher_lines_voucher ON voucher_lines(voucher_id);
            CREATE INDEX ix_voucher_lines_account ON voucher_lines(account_id);
            DELETE FROM schema_migrations WHERE version = 3;
            PRAGMA user_version = 2;
            """);
    }

    private static Task DowngradeToV4Async(BookSession session)
    {
        session.Connection.Execute(
            """
            DROP TABLE bill_allocations;
            DROP TABLE bills;
            ALTER TABLE accounts DROP COLUMN is_bill_wise;
            DROP TABLE currencies;
            DELETE FROM schema_migrations WHERE version IN (5, 6);
            PRAGMA user_version = 4;
            """);
        return Task.CompletedTask;
    }

    private static async Task DowngradeToV3Async(BookSession session)
    {
        await DowngradeToV4Async(session);
        session.Connection.Execute(
            """
            DROP TABLE voucher_line_cost_allocations;
            DROP TABLE cost_centres;
            DROP TABLE cost_categories;
            DELETE FROM schema_migrations WHERE version = 4;
            PRAGMA user_version = 3;
            """);
    }
}
