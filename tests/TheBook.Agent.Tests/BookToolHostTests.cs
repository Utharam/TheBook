using System.Text.Json;
using TheBook.Data;

namespace TheBook.Agent.Tests;

public sealed class BookToolHostTests : ToolTestBase
{
    [Fact]
    public async Task List_recent_books_reads_settings_without_a_book_and_orders_newest_first()
    {
        var directory = TempDirectory();
        var settingsPath = Path.Combine(directory, "settings.json");
        var existing = Path.Combine(directory, "existing.ledger");
        await File.WriteAllTextAsync(existing, "placeholder");
        var missing = Path.Combine(directory, "missing.ledger");
        var older = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 2, 1, 12, 30, 0, TimeSpan.Zero);
        await new AppSettingsStore(settingsPath).SaveAsync(new AppSettings(
            "Dark",
            [
                new RecentBook(missing, "Missing Co", older),
                new RecentBook(existing, "Existing Co", newer),
            ]));

        await using var host = new BookToolHost(null, settingsPath, () => FixedToday);
        var (result, json) = await CallAsync(host, ToolCatalog.ListRecentBooks);

        Assert.False(result.IsError);
        Assert.Equal(Path.GetFullPath(settingsPath), json.GetProperty("settingsPath").GetString());
        Assert.Equal(2, json.GetProperty("count").GetInt32());
        var books = json.GetProperty("books");
        Assert.Equal("Existing Co", books[0].GetProperty("name").GetString());
        Assert.Equal(existing, books[0].GetProperty("path").GetString());
        Assert.True(books[0].GetProperty("exists").GetBoolean());
        Assert.StartsWith("2026-02-01T12:30:00", books[0].GetProperty("lastOpened").GetString(), StringComparison.Ordinal);
        Assert.Equal("Missing Co", books[1].GetProperty("name").GetString());
        Assert.False(books[1].GetProperty("exists").GetBoolean());
    }

    [Fact]
    public async Task List_recent_books_tolerates_missing_corrupt_and_legacy_settings()
    {
        var directory = TempDirectory();

        await using (var host = new BookToolHost(null, Path.Combine(directory, "missing.json"), () => FixedToday))
        {
            var (result, json) = await CallAsync(host, ToolCatalog.ListRecentBooks);
            Assert.False(result.IsError);
            Assert.Equal(0, json.GetProperty("count").GetInt32());
        }

        var corruptPath = Path.Combine(directory, "corrupt.json");
        await File.WriteAllTextAsync(corruptPath, "{ not json");
        await using (var host = new BookToolHost(null, corruptPath, () => FixedToday))
        {
            var (result, json) = await CallAsync(host, ToolCatalog.ListRecentBooks);
            Assert.False(result.IsError);
            Assert.Equal(0, json.GetProperty("count").GetInt32());
        }

        var legacyPath = Path.Combine(directory, "legacy.json");
        await File.WriteAllTextAsync(
            legacyPath,
            """{ "theme": "Dark", "recentBooks": [ { "path": "C:\\Books\\acme.ledger", "name": "Acme", "lastOpened": "2026-01-01T00:00:00Z" } ] }""");
        await using (var host = new BookToolHost(null, legacyPath, () => FixedToday))
        {
            var (result, json) = await CallAsync(host, ToolCatalog.ListRecentBooks);
            Assert.False(result.IsError);
            Assert.Equal(1, json.GetProperty("count").GetInt32());
            Assert.Equal("Acme", json.GetProperty("books")[0].GetProperty("name").GetString());
        }
    }

    [Fact]
    public async Task List_recent_books_rejects_unknown_arguments()
    {
        var settingsPath = Path.Combine(TempDirectory(), "settings.json");
        await using var host = new BookToolHost(null, settingsPath, () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.ListRecentBooks, """{"limit":5}""");

        Assert.True(result.IsError);
        Assert.Contains("Unknown argument 'limit'", ErrorText(json), StringComparison.Ordinal);
    }

    [Fact]
    public void Default_settings_path_targets_local_app_data()
    {
        Assert.EndsWith(
            Path.Combine("TheBook", "settings.json"),
            BookToolHost.DefaultSettingsPath,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Book_summary_reports_identity_counts_fiscal_year_and_totals()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.BookSummary);

        Assert.False(result.IsError);
        Assert.Equal("Test Books", json.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("legalName").ValueKind);
        Assert.Equal("INR", json.GetProperty("currency").GetString());
        Assert.Equal(2, json.GetProperty("decimalPlaces").GetInt32());
        Assert.Equal(4, json.GetProperty("fiscalYearStartMonth").GetInt32());
        Assert.Equal("2026-04-01", json.GetProperty("booksStartDate").GetString());
        Assert.Equal("2026-04-30", json.GetProperty("asOf").GetString());
        Assert.Equal("2026-04-01", json.GetProperty("fiscalYear").GetProperty("start").GetString());
        Assert.Equal("2027-03-31", json.GetProperty("fiscalYear").GetProperty("end").GetString());
        Assert.Equal(6, json.GetProperty("counts").GetProperty("accounts").GetInt32());
        Assert.Equal(4, json.GetProperty("counts").GetProperty("vouchers").GetInt32());

        var totals = json.GetProperty("totals");
        Assert.Equal(63000, totals.GetProperty("assetsMinor").GetInt64());
        Assert.Equal(0, totals.GetProperty("liabilitiesMinor").GetInt64());
        Assert.Equal(63000, totals.GetProperty("equityMinor").GetInt64());
        Assert.Equal(13000, totals.GetProperty("revenueMinor").GetInt64());
        Assert.Equal(0, totals.GetProperty("expensesMinor").GetInt64());
        Assert.Equal(13000, totals.GetProperty("netProfitMinor").GetInt64());
        Assert.True(totals.GetProperty("balanceSheetBalanced").GetBoolean());
    }

    [Fact]
    public async Task List_accounts_filters_type_and_inactive_accounts()
    {
        var path = TempBook();
        var seeded = await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.ListAccounts);
        Assert.False(result.IsError);
        Assert.Equal(5, json.GetProperty("count").GetInt32());
        Assert.Equal(
            new[] { "1000", "3000", "4", "4000", "5000" },
            json.GetProperty("accounts").EnumerateArray().Select(a => a.GetProperty("code").GetString()).ToArray());
        Assert.Equal(
            seeded.CashId.ToString("D"),
            json.GetProperty("accounts")[0].GetProperty("id").GetString());

        var (_, allJson) = await CallAsync(host, ToolCatalog.ListAccounts, """{"includeInactive":true}""");
        Assert.Equal(6, allJson.GetProperty("count").GetInt32());
        Assert.Contains(
            allJson.GetProperty("accounts").EnumerateArray(),
            account => account.GetProperty("code").GetString() == "6000" &&
                       !account.GetProperty("isActive").GetBoolean());

        var (_, revenueJson) = await CallAsync(host, ToolCatalog.ListAccounts, """{"type":"revenue"}""");
        Assert.Equal(2, revenueJson.GetProperty("count").GetInt32());
        Assert.Equal(
            new[] { "4", "4000" },
            revenueJson.GetProperty("accounts").EnumerateArray().Select(a => a.GetProperty("code").GetString()).ToArray());
        Assert.True(revenueJson.GetProperty("accounts")[0].GetProperty("isGroup").GetBoolean());
    }

    [Fact]
    public async Task Search_vouchers_applies_date_type_account_text_and_limit_filters()
    {
        var path = TempBook();
        var seeded = await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        // Default period is the fiscal year start (2026-04-01) through today (2026-04-30).
        var (result, json) = await CallAsync(host, ToolCatalog.SearchVouchers);
        Assert.False(result.IsError);
        Assert.Equal("2026-04-01", json.GetProperty("from").GetString());
        Assert.Equal("2026-04-30", json.GetProperty("to").GetString());
        Assert.Equal(2, json.GetProperty("count").GetInt32());
        Assert.Equal(2, json.GetProperty("totalMatches").GetInt32());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("type").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("account").ValueKind);

        var first = json.GetProperty("vouchers")[0];
        Assert.Equal("Journal", first.GetProperty("type").GetString());
        Assert.Equal("2026-04-15", first.GetProperty("date").GetString());
        Assert.Equal("Cash sale", first.GetProperty("narration").GetString());
        Assert.Equal("INV-1", first.GetProperty("reference").GetString());
        Assert.Equal(10000, first.GetProperty("debitMinor").GetInt64());
        Assert.Equal(10000, first.GetProperty("creditMinor").GetInt64());
        var lines = first.GetProperty("lines");
        Assert.Equal(2, lines.GetArrayLength());
        var cashLine = lines.EnumerateArray().Single(line => line.GetProperty("accountId").GetString() == seeded.CashId.ToString("D"));
        Assert.Equal("1000", cashLine.GetProperty("accountCode").GetString());
        Assert.Equal("Cash", cashLine.GetProperty("accountName").GetString());
        Assert.Equal(-10000, cashLine.GetProperty("amountMinor").GetInt64());
        Assert.Equal(10000, cashLine.GetProperty("debitMinor").GetInt64());
        Assert.Equal(0, cashLine.GetProperty("creditMinor").GetInt64());

        var wide = """{"from":"2026-03-01","to":"2026-05-31"}""";
        Assert.Equal(4, (await CallAsync(host, ToolCatalog.SearchVouchers, wide)).Json.GetProperty("count").GetInt32());
        Assert.Equal(1, (await CallAsync(host, ToolCatalog.SearchVouchers, """{"from":"2026-03-01","to":"2026-05-31","type":"Payment"}""")).Json.GetProperty("count").GetInt32());

        var byCode = (await CallAsync(host, ToolCatalog.SearchVouchers, """{"from":"2026-03-01","to":"2026-05-31","account":"1000"}""")).Json;
        Assert.Equal(4, byCode.GetProperty("count").GetInt32());
        Assert.Equal("Cash", byCode.GetProperty("account").GetProperty("name").GetString());

        var byId = (await CallAsync(host, ToolCatalog.SearchVouchers, $$"""{"from":"2026-03-01","to":"2026-05-31","account":"{{seeded.SalesId:D}}"}""")).Json;
        Assert.Equal(2, byId.GetProperty("count").GetInt32());

        var byName = (await CallAsync(host, ToolCatalog.SearchVouchers, """{"from":"2026-03-01","to":"2026-05-31","account":"sales"}""")).Json;
        Assert.Equal(2, byName.GetProperty("count").GetInt32());

        var byText = (await CallAsync(host, ToolCatalog.SearchVouchers, """{"from":"2026-03-01","to":"2026-05-31","text":"rent"}""")).Json;
        Assert.Equal(1, byText.GetProperty("count").GetInt32());
        Assert.Equal("RENT-1", byText.GetProperty("vouchers")[0].GetProperty("reference").GetString());

        var byAccountText = (await CallAsync(host, ToolCatalog.SearchVouchers, wide)).Json.GetProperty("vouchers").EnumerateArray()
            .Select(v => v.GetProperty("reference").GetString()).ToArray();
        Assert.Equal(new[] { "INV-1", "RCPT-2", "RENT-1" }, byAccountText.Skip(1).ToArray());

        var limited = (await CallAsync(host, ToolCatalog.SearchVouchers, """{"from":"2026-03-01","to":"2026-05-31","limit":1}""")).Json;
        Assert.Equal(1, limited.GetProperty("count").GetInt32());
        Assert.Equal(4, limited.GetProperty("totalMatches").GetInt32());
    }

    [Fact]
    public async Task Search_vouchers_reports_argument_errors_clearly()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        async Task<string> ErrorFor(string args)
        {
            var (result, json) = await CallAsync(host, ToolCatalog.SearchVouchers, args);
            Assert.True(result.IsError, args);
            return ErrorText(json);
        }

        Assert.Contains("Unknown argument 'bogus'", await ErrorFor("""{"bogus":1}"""), StringComparison.Ordinal);
        Assert.Contains("yyyy-MM-dd", await ErrorFor("""{"from":"15/04/2026"}"""), StringComparison.Ordinal);
        Assert.Contains("Invalid date range", await ErrorFor("""{"from":"2026-05-01","to":"2026-04-01"}"""), StringComparison.Ordinal);
        Assert.Contains("expected one of", await ErrorFor("""{"type":"Refund"}"""), StringComparison.Ordinal);
        Assert.Contains("between 1 and 500", await ErrorFor("""{"limit":0}"""), StringComparison.Ordinal);
        Assert.Contains("not a posting account", await ErrorFor("""{"account":"Income"}"""), StringComparison.Ordinal);
        Assert.Contains("No account matches", await ErrorFor("""{"account":"NoSuch"}"""), StringComparison.Ordinal);
        Assert.Contains("expected a string", await ErrorFor("""{"text":42}"""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Daybook_returns_vouchers_with_lines_and_type_filter()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.Daybook);
        Assert.False(result.IsError);
        Assert.Equal("2026-04-01", json.GetProperty("from").GetString());
        Assert.Equal("2026-04-30", json.GetProperty("to").GetString());
        Assert.Equal(2, json.GetProperty("count").GetInt32());
        Assert.Equal("INR", json.GetProperty("currency").GetString());

        var receipts = (await CallAsync(host, ToolCatalog.Daybook, """{"type":"Receipt"}""")).Json;
        Assert.Equal(1, receipts.GetProperty("count").GetInt32());
        var receipt = receipts.GetProperty("vouchers")[0];
        Assert.Equal("Receipt", receipt.GetProperty("type").GetString());
        Assert.Equal("Customer payment", receipt.GetProperty("narration").GetString());
        Assert.Equal(3000, receipt.GetProperty("debitMinor").GetInt64());
        Assert.Equal(3000, receipt.GetProperty("creditMinor").GetInt64());
        var lines = receipt.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, line => line.GetProperty("accountCode").GetString() == "1000" &&
                                       line.GetProperty("amountMinor").GetInt64() == -3000 &&
                                       line.GetProperty("debitMinor").GetInt64() == 3000);
        Assert.Contains(lines, line => line.GetProperty("accountCode").GetString() == "4000" &&
                                       line.GetProperty("creditMinor").GetInt64() == 3000);

        var wide = (await CallAsync(host, ToolCatalog.Daybook, """{"from":"2026-03-01","to":"2026-05-31"}""")).Json;
        Assert.Equal(4, wide.GetProperty("count").GetInt32());
        Assert.Equal("Opening", wide.GetProperty("vouchers")[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Trial_balance_matches_report_figures()
    {
        var path = TempBook();
        var seeded = await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.TrialBalance);
        Assert.False(result.IsError);
        Assert.Equal("2026-04-01", json.GetProperty("from").GetString());
        Assert.Equal("2026-04-30", json.GetProperty("to").GetString());

        var rows = json.GetProperty("rows");
        var cash = FindByCode(rows, "1000");
        Assert.Equal(seeded.CashId.ToString("D"), cash.GetProperty("accountId").GetString());
        Assert.Equal(-50000, cash.GetProperty("openingMinor").GetInt64());
        Assert.Equal(13000, cash.GetProperty("debitMinor").GetInt64());
        Assert.Equal(0, cash.GetProperty("creditMinor").GetInt64());
        Assert.Equal(-63000, cash.GetProperty("closingMinor").GetInt64());
        Assert.Equal("Asset", cash.GetProperty("type").GetString());

        var sales = FindByCode(rows, "4000");
        Assert.Equal(13000, sales.GetProperty("creditMinor").GetInt64());
        Assert.Equal(13000, sales.GetProperty("closingMinor").GetInt64());

        var totals = json.GetProperty("totals");
        Assert.Equal(50000, totals.GetProperty("openingDebitMinor").GetInt64());
        Assert.Equal(50000, totals.GetProperty("openingCreditMinor").GetInt64());
        Assert.Equal(13000, totals.GetProperty("debitMinor").GetInt64());
        Assert.Equal(13000, totals.GetProperty("creditMinor").GetInt64());
        Assert.Equal(63000, totals.GetProperty("closingDebitMinor").GetInt64());
        Assert.Equal(63000, totals.GetProperty("closingCreditMinor").GetInt64());
        Assert.True(totals.GetProperty("isBalanced").GetBoolean());

        var explicitPeriod = (await CallAsync(host, ToolCatalog.TrialBalance, """{"from":"2026-04-01","to":"2026-05-31"}""")).Json;
        Assert.Equal(-62000, FindByCode(explicitPeriod.GetProperty("rows"), "1000").GetProperty("closingMinor").GetInt64());
    }

    [Fact]
    public async Task Profit_and_loss_defaults_to_fiscal_year_and_handles_explicit_period()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.ProfitAndLoss);
        Assert.False(result.IsError);
        Assert.Equal("2026-04-01", json.GetProperty("from").GetString());
        Assert.Equal("2026-04-30", json.GetProperty("to").GetString());
        Assert.Equal(13000, json.GetProperty("totals").GetProperty("revenueMinor").GetInt64());
        Assert.Equal(0, json.GetProperty("totals").GetProperty("expensesMinor").GetInt64());
        Assert.Equal(13000, json.GetProperty("totals").GetProperty("netProfitMinor").GetInt64());
        Assert.Equal(13000, FindByCode(json.GetProperty("rows"), "4000").GetProperty("amountMinor").GetInt64());
        Assert.Equal(13000, FindByCode(json.GetProperty("rows"), "4").GetProperty("amountMinor").GetInt64());

        var may = (await CallAsync(host, ToolCatalog.ProfitAndLoss, """{"from":"2026-04-01","to":"2026-05-31"}""")).Json;
        Assert.Equal(13000, may.GetProperty("totals").GetProperty("revenueMinor").GetInt64());
        Assert.Equal(1000, may.GetProperty("totals").GetProperty("expensesMinor").GetInt64());
        Assert.Equal(12000, may.GetProperty("totals").GetProperty("netProfitMinor").GetInt64());
        Assert.Equal(1000, FindByCode(may.GetProperty("rows"), "5000").GetProperty("amountMinor").GetInt64());
    }

    [Fact]
    public async Task Balance_sheet_defaults_to_today_and_accepts_as_of()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var (result, json) = await CallAsync(host, ToolCatalog.BalanceSheet);
        Assert.False(result.IsError);
        Assert.Equal("2026-04-30", json.GetProperty("asOf").GetString());
        var totals = json.GetProperty("totals");
        Assert.Equal(63000, totals.GetProperty("assetsMinor").GetInt64());
        Assert.Equal(0, totals.GetProperty("liabilitiesMinor").GetInt64());
        Assert.Equal(63000, totals.GetProperty("equityMinor").GetInt64());
        Assert.True(totals.GetProperty("isBalanced").GetBoolean());

        var rows = json.GetProperty("rows");
        var cash = FindByCode(rows, "1000");
        Assert.Equal("Assets", cash.GetProperty("section").GetString());
        Assert.Equal(63000, cash.GetProperty("amountMinor").GetInt64());
        Assert.False(cash.GetProperty("isSynthetic").GetBoolean());
        var currentEarnings = rows.EnumerateArray().Single(row =>
            row.GetProperty("name").GetString() == "Current year earnings");
        Assert.Equal("Equity", currentEarnings.GetProperty("section").GetString());
        Assert.Equal(13000, currentEarnings.GetProperty("amountMinor").GetInt64());
        Assert.True(currentEarnings.GetProperty("isSynthetic").GetBoolean());

        var may = (await CallAsync(host, ToolCatalog.BalanceSheet, """{"asOf":"2026-05-31"}""")).Json;
        Assert.Equal("2026-05-31", may.GetProperty("asOf").GetString());
        Assert.Equal(62000, may.GetProperty("totals").GetProperty("assetsMinor").GetInt64());
        Assert.Equal(62000, may.GetProperty("totals").GetProperty("equityMinor").GetInt64());
        Assert.Equal(12000, FindByName(may.GetProperty("rows"), "Current year earnings").GetProperty("amountMinor").GetInt64());
        Assert.True(may.GetProperty("totals").GetProperty("isBalanced").GetBoolean());
    }

    [Fact]
    public async Task Ledger_statement_accepts_id_code_and_name()
    {
        var path = TempBook();
        var seeded = await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        foreach (var args in new[]
                 {
                     $$"""{"accountId":"{{seeded.CashId:D}}"}""",
                     """{"account":"1000"}""",
                     """{"account":"cash"}""",
                     $$"""{"account":"{{seeded.CashId:D}}"}""",
                 })
        {
            var (result, json) = await CallAsync(host, ToolCatalog.LedgerStatement, args);
            Assert.False(result.IsError, args);
            Assert.Equal("2026-04-01", json.GetProperty("from").GetString());
            Assert.Equal("2026-04-30", json.GetProperty("to").GetString());
            Assert.Equal(seeded.CashId.ToString("D"), json.GetProperty("account").GetProperty("id").GetString());
            Assert.Equal("1000", json.GetProperty("account").GetProperty("code").GetString());
            Assert.Equal("Cash", json.GetProperty("account").GetProperty("name").GetString());
            Assert.Equal(-50000, json.GetProperty("openingMinor").GetInt64());
            Assert.Equal(-63000, json.GetProperty("closingMinor").GetInt64());

            var lines = json.GetProperty("lines");
            Assert.Equal(2, lines.GetArrayLength());
            Assert.Equal("2026-04-15", lines[0].GetProperty("date").GetString());
            Assert.Equal("Journal", lines[0].GetProperty("type").GetString());
            Assert.Equal(10000, lines[0].GetProperty("debitMinor").GetInt64());
            Assert.Equal(0, lines[0].GetProperty("creditMinor").GetInt64());
            Assert.Equal(-60000, lines[0].GetProperty("runningMinor").GetInt64());
            Assert.Equal(-63000, lines[1].GetProperty("runningMinor").GetInt64());
            Assert.True(Guid.TryParse(lines[0].GetProperty("voucherId").GetString(), out _));
        }

        var sales = (await CallAsync(host, ToolCatalog.LedgerStatement, """{"account":"4000"}""")).Json;
        Assert.Equal(0, sales.GetProperty("openingMinor").GetInt64());
        Assert.Equal(13000, sales.GetProperty("closingMinor").GetInt64());
        Assert.Equal(2, sales.GetProperty("lines").GetArrayLength());

        var may = (await CallAsync(host, ToolCatalog.LedgerStatement, """{"account":"1000","to":"2026-05-31"}""")).Json;
        Assert.Equal(3, may.GetProperty("lines").GetArrayLength());
        Assert.Equal(-62000, may.GetProperty("closingMinor").GetInt64());
    }

    [Fact]
    public async Task Ledger_statement_reports_account_errors_clearly()
    {
        var path = TempBook();
        var seeded = await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        async Task<string> ErrorFor(string args)
        {
            var (result, json) = await CallAsync(host, ToolCatalog.LedgerStatement, args);
            Assert.True(result.IsError, args);
            return ErrorText(json);
        }

        Assert.Contains("Provide either 'accountId' or 'account'", await ErrorFor("{}"), StringComparison.Ordinal);
        Assert.Contains("not both", await ErrorFor($$"""{"accountId":"{{seeded.CashId:D}}","account":"1000"}"""), StringComparison.Ordinal);
        Assert.Contains("expected a GUID", await ErrorFor("""{"accountId":"not-a-guid"}"""), StringComparison.Ordinal);
        Assert.Contains("Account not found", await ErrorFor($$"""{"accountId":"{{Guid.NewGuid():D}}"}"""), StringComparison.Ordinal);
        Assert.Contains("not a posting account", await ErrorFor("""{"account":"Income"}"""), StringComparison.Ordinal);
        Assert.Contains("not a posting account", await ErrorFor($$"""{"accountId":"{{seeded.IncomeGroupId:D}}"}"""), StringComparison.Ordinal);
        Assert.Contains("No account matches", await ErrorFor("""{"account":"Nope"}"""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_tool_bad_arguments_and_non_object_arguments_are_error_results()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var unknown = await host.ExecuteAsync("post_voucher", Args());
        Assert.True(unknown.IsError);
        using (var document = JsonDocument.Parse(unknown.Text))
        {
            Assert.Contains("Unknown tool 'post_voucher'", ErrorText(document.RootElement), StringComparison.Ordinal);
            Assert.Contains("book_summary", ErrorText(document.RootElement), StringComparison.Ordinal);
        }

        var extra = await CallAsync(host, ToolCatalog.BookSummary, """{"anything":true}""");
        Assert.True(extra.Result.IsError);
        Assert.Contains("This tool takes no arguments", ErrorText(extra.Json), StringComparison.Ordinal);

        var wrongShape = await host.ExecuteAsync(ToolCatalog.Daybook, Args("[]"));
        Assert.True(wrongShape.IsError);
        using (var document = JsonDocument.Parse(wrongShape.Text))
        {
            Assert.Contains("must be a JSON object", ErrorText(document.RootElement), StringComparison.Ordinal);
        }

        var badDate = await CallAsync(host, ToolCatalog.BalanceSheet, """{"asOf":"2026-13-40"}""");
        Assert.True(badDate.Result.IsError);
        Assert.Contains("yyyy-MM-dd", ErrorText(badDate.Json), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_book_path_and_missing_file_return_helpful_errors()
    {
        var directory = TempDirectory();
        var settingsPath = Path.Combine(directory, "settings.json");

        await using (var host = new BookToolHost(null, settingsPath, () => FixedToday))
        {
            var (result, json) = await CallAsync(host, ToolCatalog.BookSummary);
            Assert.True(result.IsError);
            Assert.Contains("--book", ErrorText(json), StringComparison.Ordinal);
            Assert.Contains("THEBOOK_BOOK", ErrorText(json), StringComparison.Ordinal);

            // list_recent_books still works with no book.
            var (recentResult, recentJson) = await CallAsync(host, ToolCatalog.ListRecentBooks);
            Assert.False(recentResult.IsError);
            Assert.Equal(0, recentJson.GetProperty("count").GetInt32());
        }

        await using (var host = new BookToolHost(Path.Combine(directory, "missing.ledger"), settingsPath, () => FixedToday))
        {
            var (result, json) = await CallAsync(host, ToolCatalog.BookSummary);
            Assert.True(result.IsError);
            Assert.Contains("does not exist", ErrorText(json), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Disposed_host_rejects_calls()
    {
        var settingsPath = Path.Combine(TempDirectory(), "settings.json");
        var host = new BookToolHost(null, settingsPath, () => FixedToday);
        host.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => host.ExecuteAsync(ToolCatalog.ListRecentBooks, Args()));
    }

    [Fact]
    public async Task Concurrent_calls_on_one_host_all_succeed()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, todayProvider: () => FixedToday);

        var tasks = Enumerable.Range(0, 12)
            .Select(index => index % 2 == 0
                ? host.ExecuteAsync(ToolCatalog.BookSummary, Args())
                : host.ExecuteAsync(ToolCatalog.TrialBalance, Args()))
            .ToArray();
        var results = await Task.WhenAll(tasks);

        Assert.All(results, result => Assert.False(result.IsError, result.Text));
        foreach (var result in results)
        {
            using var document = JsonDocument.Parse(result.Text);
            Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        }
    }

    private static JsonElement FindByCode(JsonElement rows, string code) =>
        rows.EnumerateArray().Single(row => row.GetProperty("code").GetString() == code);

    private static JsonElement FindByName(JsonElement rows, string name) =>
        rows.EnumerateArray().Single(row => row.GetProperty("name").GetString() == name);
}
