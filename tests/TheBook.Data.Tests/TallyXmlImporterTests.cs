using System.Data;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Data.Tests;

public class TallyXmlImporterTests : BookTest
{
    [Fact]
    public async Task Imports_accounts_opening_and_vouchers_with_book_numbering()
    {
        var settings = MakeSettings();
        var accounts = new[]
        {
            new TallyPlannedAccount("L001", "Cash", AccountType.Asset, false, null),
            new TallyPlannedAccount("L002", "Capital", AccountType.Equity, false, null),
            new TallyPlannedAccount("L003", "Sales", AccountType.Revenue, false, null),
        };
        var openingLines = new[]
        {
            new TallyPlannedOpeningLine("L001", DebitCredit.Debit, 50000),
            new TallyPlannedOpeningLine("L002", DebitCredit.Credit, 50000),
        };
        var journalDate = new DateOnly(2026, 4, 5);
        var vouchers = new[]
        {
            new TallyPlannedVoucher(
                VoucherType.Journal,
                journalDate,
                "Cash sale",
                "INV-1",
                [
                    new TallyPlannedVoucherLine("L001", -2500),
                    new TallyPlannedVoucherLine("L003", 2500),
                ]),
        };
        var plan = BuildPlan("Test Books", settings, accounts, openingLines, vouchers);
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var result = await TallyXmlImporter.ImportAsync(session, plan);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Equal(3, result.AccountsImported);
        Assert.Equal(2, result.VouchersImported);
        Assert.Empty(result.Errors);

        var storedAccounts = await new AccountRepository(session).GetAllAsync();
        Assert.Equal(3, storedAccounts.Count);
        var cash = Assert.Single(storedAccounts, a => a.Code == "L001");
        Assert.Equal("Cash", cash.Name);
        Assert.Equal(AccountType.Asset, cash.Type);
        Assert.False(cash.IsGroup);
        Assert.True(cash.IsActive);
        Assert.Null(cash.ParentId);
        var capital = Assert.Single(storedAccounts, a => a.Code == "L002");
        Assert.Equal("Capital", capital.Name);
        Assert.Equal(AccountType.Equity, capital.Type);
        var sales = Assert.Single(storedAccounts, a => a.Code == "L003");
        Assert.Equal("Sales", sales.Name);
        Assert.Equal(AccountType.Revenue, sales.Type);

        var repository = new VoucherRepository(session);
        var vouchersInBook = await session.Connection.QueryAsync<string>(
            "SELECT id FROM vouchers ORDER BY number;");
        var storedVouchers = new List<Voucher>();
        foreach (var id in vouchersInBook)
        {
            storedVouchers.Add((await repository.GetAsync(Guid.ParseExact(id, "N")))!);
        }

        Assert.Equal(2, storedVouchers.Count);
        var opening = Assert.Single(storedVouchers, v => v.Type == VoucherType.Opening);
        Assert.Equal("OP-2025-0001", opening.Number);
        Assert.Equal(new DateOnly(2026, 3, 31), opening.Date);
        Assert.Equal("Opening balances", opening.Narration);
        Assert.Null(opening.Reference);
        Assert.Equal(2, opening.Lines.Count);
        var openingAmounts = opening.Lines.ToDictionary(line => line.AccountId, line => line.AmountMinor);
        Assert.Equal(-50000, openingAmounts[cash.Id]);
        Assert.Equal(50000, openingAmounts[capital.Id]);

        var journal = Assert.Single(storedVouchers, v => v.Type == VoucherType.Journal);
        Assert.Equal("JV-2026-0001", journal.Number);
        Assert.Equal(journalDate, journal.Date);
        Assert.Equal("Cash sale", journal.Narration);
        Assert.Equal("INV-1", journal.Reference);
        var journalAmounts = journal.Lines.ToDictionary(line => line.AccountId, line => line.AmountMinor);
        Assert.Equal(-2500, journalAmounts[cash.Id]);
        Assert.Equal(2500, journalAmounts[sales.Id]);
    }

    [Fact]
    public async Task Imports_accounts_and_opening_with_no_transactions()
    {
        var options = new TallyImportOptions("Imported Co", "INR", 2, 4, new DateOnly(2020, 4, 1));
        var masters = new TallyMasterExport(
            "Demo Co",
            [
                Group("Current Assets", deemedPositive: true),
                Group("Capital Account"),
            ],
            [
                Ledger("Cash", "Current Assets", "-500.00"),
                Ledger("Capital", "Capital Account", "500.00"),
            ],
            "INR",
            2);
        var plan = TallyXmlImportPlanner.Plan(masters, new TallyVoucherExport(null, []), options);
        Assert.False(plan.HasErrors);
        Assert.Equal(4, plan.Accounts.Count);
        Assert.Equal(2, plan.OpeningLines.Count);
        Assert.Empty(plan.Vouchers);
        var settings = MakeSettings("Imported Co", options.BooksStartDate);

        await using (var session = await BookSession.CreateAsync(TempBook(), settings))
        {
            var result = await TallyXmlImporter.ImportAsync(session, plan);

            Assert.True(result.Success, string.Join(" ", result.Errors));
            Assert.Equal(4, result.AccountsImported);
            Assert.Equal(1, result.VouchersImported);
            Assert.Empty(result.Errors);

            var accounts = await new AccountRepository(session).GetAllAsync();
            Assert.Equal(4, accounts.Count);
            var currentAssets = Assert.Single(accounts, a => a.Code == "G001");
            Assert.True(currentAssets.IsGroup);
            Assert.Equal(AccountType.Asset, currentAssets.Type);
            Assert.Null(currentAssets.ParentId);
            var capitalGroup = Assert.Single(accounts, a => a.Code == "G002");
            Assert.True(capitalGroup.IsGroup);
            Assert.Equal(AccountType.Equity, capitalGroup.Type);
            Assert.Null(capitalGroup.ParentId);
            var cash = Assert.Single(accounts, a => a.Code == "L001");
            Assert.Equal("Cash", cash.Name);
            Assert.Equal(AccountType.Asset, cash.Type);
            Assert.Equal(currentAssets.Id, cash.ParentId);
            var capital = Assert.Single(accounts, a => a.Code == "L002");
            Assert.Equal("Capital", capital.Name);
            Assert.Equal(AccountType.Equity, capital.Type);
            Assert.Equal(capitalGroup.Id, capital.ParentId);

            Assert.Equal(
                1,
                await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
            var openingId = await session.Connection.ExecuteScalarAsync<string>(
                "SELECT id FROM vouchers WHERE type = 'Opening';");
            var opening = await new VoucherRepository(session).GetAsync(Guid.ParseExact(openingId!, "N"));
            Assert.NotNull(opening);
            Assert.Equal(new DateOnly(2020, 3, 31), opening!.Date);
            Assert.Equal("Opening balances", opening.Narration);
            var amounts = opening.Lines.ToDictionary(line => line.AccountId, line => line.AmountMinor);
            Assert.Equal(-50000, amounts[cash.Id]);
            Assert.Equal(50000, amounts[capital.Id]);
        }

        // A plan with zero opening lines posts no Opening voucher at all.
        var zeroOpeningPlan = TallyXmlImportPlanner.Plan(
            new TallyMasterExport(
                "Demo Co",
                [Group("Current Assets", deemedPositive: true)],
                [Ledger("Cash", "Current Assets")],
                "INR",
                2),
            new TallyVoucherExport(null, []),
            options);
        Assert.False(zeroOpeningPlan.HasErrors);
        Assert.Empty(zeroOpeningPlan.OpeningLines);

        await using (var zeroSession = await BookSession.CreateAsync(
                         TempBook(),
                         MakeSettings("Imported Co", options.BooksStartDate)))
        {
            var zeroResult = await TallyXmlImporter.ImportAsync(zeroSession, zeroOpeningPlan);

            Assert.True(zeroResult.Success, string.Join(" ", zeroResult.Errors));
            Assert.Equal(2, zeroResult.AccountsImported);
            Assert.Equal(0, zeroResult.VouchersImported);
            Assert.Equal(
                2,
                await zeroSession.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM accounts;"));
            Assert.Equal(
                0,
                await zeroSession.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
            Assert.Equal(
                0,
                await zeroSession.Connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM number_sequences;"));
        }
    }

    [Fact]
    public async Task Invalid_supported_voucher_rolls_back_all_rows()
    {
        var settings = MakeSettings();
        var accounts = new[]
        {
            new TallyPlannedAccount("L001", "Cash", AccountType.Asset, false, null),
            new TallyPlannedAccount("L002", "Sales", AccountType.Revenue, false, null),
        };
        var unbalanced = new TallyPlannedVoucher(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            null,
            null,
            [
                new TallyPlannedVoucherLine("L001", -1000),
                new TallyPlannedVoucherLine("L002", 900),
            ]);
        var plan = BuildPlan("Test Books", settings, accounts, [], [unbalanced]);
        Assert.False(plan.HasErrors);
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var result = await TallyXmlImporter.ImportAsync(session, plan);

        Assert.False(result.Success);
        Assert.Equal(0, result.AccountsImported);
        Assert.Equal(0, result.VouchersImported);
        Assert.Contains(
            result.Errors,
            error => error.Contains("Voucher 1:", StringComparison.Ordinal) &&
                     error.Contains("Credits are short by 1.00", StringComparison.Ordinal));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM accounts;"));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM voucher_lines;"));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM number_sequences;"));
    }

    [Fact]
    public async Task Error_plan_returns_failure_without_writing()
    {
        var settings = MakeSettings();
        var plan = BuildPlan(
            "Test Books",
            settings,
            [new TallyPlannedAccount("L001", "Cash", AccountType.Asset, false, null)],
            [],
            [],
            errors: ["The export is invalid."]);
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var result = await TallyXmlImporter.ImportAsync(session, plan);

        Assert.False(result.Success);
        Assert.Equal(0, result.AccountsImported);
        Assert.Equal(0, result.VouchersImported);
        Assert.Equal(["The export is invalid."], result.Errors);
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM accounts;"));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
    }

    [Fact]
    public async Task Batch_posting_leaves_transaction_ownership_to_caller()
    {
        var settings = MakeSettings();
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var (cashId, salesId) = await SeedCashAndSalesAsync(session);
        var draft = new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "Imported",
            null,
            [
                new VoucherLineDraft(cashId, -2500, null),
                new VoucherLineDraft(salesId, 2500, null),
            ]);

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        var result = await new PostingService(session).PostImportedInTransactionAsync([draft], tx);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var voucher = Assert.Single(result.Vouchers);
        Assert.Equal("JV-2026-0001", voucher.Number);
        Assert.Equal(
            1,
            await session.Connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM vouchers;",
                    transaction: tx)));

        await tx.RollbackAsync();

        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM voucher_lines;"));
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM number_sequences;"));
    }

    [Fact]
    public async Task Batch_posting_rejects_existing_opening_without_inserting()
    {
        var settings = MakeSettings();
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var (cashId, salesId) = await SeedCashAndSalesAsync(session);
        var posting = new PostingService(session);
        var openingDraft = new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening balances",
            null,
            [
                new VoucherLineDraft(cashId, -50000, null),
                new VoucherLineDraft(salesId, 50000, null),
            ]);
        var first = await posting.PostOpeningAsync(openingDraft);
        Assert.True(first.Success, string.Join(" ", first.Errors));

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        var result = await posting.PostImportedInTransactionAsync([openingDraft], tx);

        Assert.False(result.Success);
        Assert.Empty(result.Vouchers);
        Assert.Contains(
            result.Errors,
            error => error.Contains("Voucher 1:", StringComparison.Ordinal) &&
                     error.Contains("already exists", StringComparison.OrdinalIgnoreCase));
        await tx.CommitAsync();
        Assert.Equal(
            1,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(
            1,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM number_sequences;"));
    }

    [Fact]
    public async Task Batch_posting_rejects_more_than_one_opening_draft()
    {
        var settings = MakeSettings();
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var (cashId, salesId) = await SeedCashAndSalesAsync(session);
        var openingDraft = new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening balances",
            null,
            [
                new VoucherLineDraft(cashId, -50000, null),
                new VoucherLineDraft(salesId, 50000, null),
            ]);

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        var result = await new PostingService(session).PostImportedInTransactionAsync(
            [openingDraft, openingDraft],
            tx);

        Assert.False(result.Success);
        Assert.Empty(result.Vouchers);
        Assert.Contains(
            result.Errors,
            error => error.Contains("Voucher 2:", StringComparison.Ordinal) &&
                     error.Contains("only one", StringComparison.OrdinalIgnoreCase));
        await tx.RollbackAsync();
        Assert.Equal(
            0,
            await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;"));
    }

    [Fact]
    public async Task Create_from_tally_creates_unseeded_book_and_tracks_recent()
    {
        var recentStorePath = Path.Combine(TempDirectory(), "settings.json");
        var library = new CompanyLibraryService(
            new RecentBooksStore(new AppSettingsStore(recentStorePath)));
        var bookPath = TempBook();
        var options = new TallyImportOptions("Imported Co", "INR", 2, 4, new DateOnly(2026, 4, 1));
        var plan = TallyXmlImportPlanner.Plan(
            new TallyMasterExport(
                "Demo Co",
                [
                    Group("Current Assets", deemedPositive: true),
                    Group("Capital Account"),
                ],
                [
                    Ledger("Cash", "Current Assets", "-500.00"),
                    Ledger("Capital", "Capital Account", "500.00"),
                ],
                "INR",
                2),
            new TallyVoucherExport(null, []),
            options);
        Assert.False(plan.HasErrors);
        var settings = MakeSettings("Imported Co", options.BooksStartDate);

        await using (var session = await library.CreateFromTallyAsync(bookPath, settings, plan))
        {
            Assert.Equal(Path.GetFullPath(bookPath), session.Path);
            Assert.Equal("Imported Co", session.Settings.Name);
            Assert.Equal("INR", session.Settings.Currency);

            var accounts = await new AccountRepository(session).GetAllAsync();
            Assert.Equal(plan.Accounts.Count, accounts.Count);
            Assert.DoesNotContain(accounts, a => a.Code is "1" or "2" or "3" or "4" or "5");
            Assert.DoesNotContain(accounts, a => a.Code is "1000" or "4000" or "5000");
            Assert.Equal(
                0,
                await session.Connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM flow_templates;"));
            Assert.Equal(
                1,
                await session.Connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM vouchers WHERE type = 'Opening';"));
            Assert.Equal(
                1,
                await session.Connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM vouchers;"));
        }

        var entry = Assert.Single(await library.GetRecentAsync());
        Assert.Equal(Path.GetFullPath(bookPath), entry.Path);
        Assert.Equal("Imported Co", entry.Name);
    }

    [Fact]
    public async Task Create_from_tally_removes_partial_file_when_import_fails_and_never_overwrites()
    {
        var recentStorePath = Path.Combine(TempDirectory(), "settings.json");
        var library = new CompanyLibraryService(
            new RecentBooksStore(new AppSettingsStore(recentStorePath)));
        var failingPath = TempBook();
        var settings = MakeSettings("Imported Co", new DateOnly(2026, 4, 1));
        var failingPlan = BuildPlan(
            "Imported Co",
            settings,
            [],
            [],
            [],
            errors: ["The export is invalid."]);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => library.CreateFromTallyAsync(failingPath, settings, failingPlan));

        Assert.Contains("The export is invalid.", error.Message);
        Assert.False(File.Exists(failingPath));
        Assert.Empty(await library.GetRecentAsync());

        var existingPath = TempBook();
        await File.WriteAllTextAsync(existingPath, "keep me");
        var validPlan = TallyXmlImportPlanner.Plan(
            new TallyMasterExport(
                "Demo Co",
                [Group("Current Assets", deemedPositive: true)],
                [Ledger("Cash", "Current Assets")],
                "INR",
                2),
            new TallyVoucherExport(null, []),
            new TallyImportOptions("Imported Co", "INR", 2, 4, settings.BooksStartDate));
        Assert.False(validPlan.HasErrors);

        await Assert.ThrowsAsync<IOException>(
            () => library.CreateFromTallyAsync(existingPath, settings, validPlan));

        Assert.Equal("keep me", await File.ReadAllTextAsync(existingPath));
        Assert.Empty(await library.GetRecentAsync());
    }

    [Fact]
    public async Task Create_from_tally_removes_file_when_tracking_fails()
    {
        var blockingDirectory = TempDirectory();
        var library = new CompanyLibraryService(
            new RecentBooksStore(new AppSettingsStore(blockingDirectory)));
        var bookPath = TempBook();
        var options = new TallyImportOptions("Imported Co", "INR", 2, 4, new DateOnly(2026, 4, 1));
        var plan = TallyXmlImportPlanner.Plan(
            new TallyMasterExport(
                "Demo Co",
                [Group("Current Assets", deemedPositive: true)],
                [Ledger("Cash", "Current Assets")],
                "INR",
                2),
            new TallyVoucherExport(null, []),
            options);
        Assert.False(plan.HasErrors);
        var settings = MakeSettings("Imported Co", options.BooksStartDate);

        var error = await Record.ExceptionAsync(
            () => library.CreateFromTallyAsync(bookPath, settings, plan));

        Assert.NotNull(error);
        Assert.False(File.Exists(bookPath));
    }

    private static BookSettings MakeSettings(string name = "Test Books", DateOnly? booksStart = null) =>
        new(name, "INR", 2, 4, booksStart ?? new DateOnly(2026, 4, 1));

    private static TallyImportPlan BuildPlan(
        string bookName,
        BookSettings settings,
        IReadOnlyList<TallyPlannedAccount> accounts,
        IReadOnlyList<TallyPlannedOpeningLine> openingLines,
        IReadOnlyList<TallyPlannedVoucher> vouchers,
        IReadOnlyList<string>? errors = null)
    {
        var options = new TallyImportOptions(
            bookName,
            settings.Currency,
            settings.DecimalPlaces,
            settings.FiscalYearStartMonth,
            settings.BooksStartDate);
        var summary = new TallyImportSummary(
            accounts.Count(a => a.IsGroup),
            accounts.Count(a => !a.IsGroup),
            openingLines.Count,
            0,
            null,
            [],
            [],
            []);
        return new TallyImportPlan(
            options,
            bookName,
            accounts,
            openingLines,
            vouchers,
            summary,
            errors ?? []);
    }

    private static async Task<(Guid CashId, Guid SalesId)> SeedCashAndSalesAsync(BookSession session)
    {
        var repository = new AccountRepository(session);
        var cash = await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null));
        var sales = await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null));
        return (cash.Id, sales.Id);
    }

    private static TallyGroupRecord Group(
        string name,
        bool revenue = false,
        bool deemedPositive = false) =>
        new(name, null, revenue, deemedPositive, false);

    private static TallyLedgerRecord Ledger(string name, string? parent, string? opening = null) =>
        new(name, parent, opening, false);
}
