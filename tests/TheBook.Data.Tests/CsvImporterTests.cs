using System.Text;
using Dapper;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport;

namespace TheBook.Data.Tests;

public class CsvImporterTests : BookTest
{
    private static Stream Csv(string text) =>
        new MemoryStream(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task Csv_imports_coa_and_opening()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string coa = """
            code,name,type,parent,group,active
            1,Assets,Asset,,true,
            1000,Cash,Asset,1,false,true
            3,Equity,Equity,,true,
            3000,Capital,Equity,3,false,
            """;
        var coaResult = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(coa));
        Assert.True(coaResult.Success);
        Assert.Equal(4, coaResult.Imported);
        Assert.Empty(coaResult.Errors);

        var accounts = await new AccountRepository(session).GetAllAsync();
        Assert.Equal(4, accounts.Count);
        var assets = accounts.Single(a => a.Code == "1");
        var cash = accounts.Single(a => a.Code == "1000");
        Assert.True(assets.IsGroup);
        Assert.Equal(assets.Id, cash.ParentId);
        Assert.True(cash.IsActive);
        Assert.Equal(AccountType.Equity, accounts.Single(a => a.Code == "3000").Type);

        const string opening = """
            code,debit,credit
            1000,500.00,
            3000,,500.00
            """;
        var openingResult = await CsvImporter.ImportOpeningBalancesAsync(session, Csv(opening));
        Assert.True(openingResult.Success);
        Assert.Equal(2, openingResult.Imported);
        Assert.Empty(openingResult.Errors);

        var openingId = await session.Connection.ExecuteScalarAsync<string?>(
            "SELECT id FROM vouchers WHERE type = 'Opening';");
        Assert.NotNull(openingId);
        var voucher = await new VoucherRepository(session)
            .GetAsync(Guid.ParseExact(openingId!, "N"));
        Assert.NotNull(voucher);
        Assert.Equal(new DateOnly(2025, 12, 31), voucher!.Date);
        Assert.Equal(2, voucher.Lines.Count);
        var cashLine = voucher.Lines.Single(line => line.AccountId == cash.Id);
        // Debits are negative minor units; credits positive.
        Assert.Equal(-50000, cashLine.AmountMinor);
        Assert.Equal(50000, voucher.Lines.Single(line => line.AccountId != cash.Id).AmountMinor);
    }

    [Fact]
    public async Task Csv_imports_child_rows_before_parents()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string coa = """
            code,name,type,parent,group,active
            1000,Cash,Asset,1,false,true
            1,Assets,Asset,,true,
            """;
        var result = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(coa));

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var accounts = await new AccountRepository(session).GetAllAsync();
        var assets = accounts.Single(a => a.Code == "1");
        Assert.Equal(assets.Id, accounts.Single(a => a.Code == "1000").ParentId);
    }

    [Fact]
    public async Task Csv_rejects_posting_parents_and_type_mismatches()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string postingParent = """
            code,name,type,parent,group,active
            1,Assets,Asset,,false,
            1000,Cash,Asset,1,false,true
            """;
        var postingResult = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(postingParent));
        Assert.False(postingResult.Success);
        Assert.Contains(
            postingResult.Errors,
            error => error.Contains("posting account", StringComparison.OrdinalIgnoreCase));

        const string typeMismatch = """
            code,name,type,parent,group,active
            2,Assets,Asset,,true,
            2000,Loan,Liability,2,false,true
            """;
        var mismatchResult = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(typeMismatch));
        Assert.False(mismatchResult.Success);
        Assert.Contains(
            mismatchResult.Errors,
            error => error.Contains("does not match", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Csv_opening_rejects_amounts_beyond_book_precision()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string coa = """
            code,name,type
            1000,Cash,Asset
            3000,Capital,Equity
            """;
        Assert.True((await CsvImporter.ImportChartOfAccountsAsync(session, Csv(coa))).Success);

        const string opening = """
            code,debit,credit
            1000,500.125,
            3000,,500.12
            """;
        var result = await CsvImporter.ImportOpeningBalancesAsync(session, Csv(opening));

        Assert.False(result.Success);
        Assert.Contains(
            result.Errors,
            error => error.Contains("decimal places", StringComparison.OrdinalIgnoreCase));
        var vouchers = await session.Connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM vouchers;");
        Assert.Equal(0, vouchers);
    }

    [Fact]
    public async Task Csv_coa_is_atomic_when_a_row_is_invalid()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string coa = """
            code,name,type,parent,group,active
            1,Assets,Asset,,true,
            1000,Cash,Liabilitiy,9,false,true
            3000,Capital,Equity,99,false,
            """;
        var result = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(coa));

        Assert.False(result.Success);
        Assert.Equal(0, result.Imported);
        Assert.Contains(result.Errors, e => e.Contains("Liabilitiy", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, e => e.Contains("'99'", StringComparison.Ordinal));
        var count = await session.Connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM accounts;");
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Csv_coa_rejects_duplicate_and_existing_codes()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string first = """
            code,name,type
            1000,Cash,Asset
            """;
        Assert.True((await CsvImporter.ImportChartOfAccountsAsync(session, Csv(first))).Success);

        const string duplicateInFile = """
            code,name,type
            1000,Cash Two,Asset
            1000,Cash Three,Asset
            """;
        var duplicateResult = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(duplicateInFile));
        Assert.False(duplicateResult.Success);
        Assert.Contains(duplicateResult.Errors, e => e.Contains("1000", StringComparison.Ordinal));

        const string existing = """
            code,name,type
            1000,Cash Again,Asset
            """;
        var existingResult = await CsvImporter.ImportChartOfAccountsAsync(session, Csv(existing));
        Assert.False(existingResult.Success);
        Assert.Contains(existingResult.Errors, e => e.Contains("already exists", StringComparison.Ordinal));

        var count = await session.Connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM accounts;");
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Csv_opening_rejects_unbalanced_rows()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string coa = """
            code,name,type
            1000,Cash,Asset
            3000,Capital,Equity
            """;
        Assert.True((await CsvImporter.ImportChartOfAccountsAsync(session, Csv(coa))).Success);

        const string opening = """
            code,debit,credit
            1000,500.00,
            3000,,400.00
            """;
        var result = await CsvImporter.ImportOpeningBalancesAsync(session, Csv(opening));

        Assert.False(result.Success);
        Assert.Equal(0, result.Imported);
        Assert.Contains(result.Errors, e => e.Contains("balance", StringComparison.OrdinalIgnoreCase));
        var count = await session.Connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM vouchers;");
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Csv_opening_requires_a_debit_or_credit()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        const string coa = """
            code,name,type
            1000,Cash,Asset
            3000,Capital,Equity
            """;
        Assert.True((await CsvImporter.ImportChartOfAccountsAsync(session, Csv(coa))).Success);

        const string opening = """
            code,debit,credit
            1000,500.00,500.00
            3000,,
            """;
        var result = await CsvImporter.ImportOpeningBalancesAsync(session, Csv(opening));

        Assert.False(result.Success);
        Assert.Equal(2, result.Errors.Count(e => e.Contains("debit or credit", StringComparison.Ordinal)));
    }
}
