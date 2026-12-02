using System.Text.Json;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport;

namespace TheBook.Data.Tests;

public class JsonExporterTests : BookTest
{
    [Fact]
    public async Task Json_export_contains_accounts_and_vouchers()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        var repository = new AccountRepository(session);
        var cashId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var salesId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;

        var draft = new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 1, 15),
            "First sale",
            "REF-1",
            [
                new VoucherLineDraft(cashId, -2500, null),
                new VoucherLineDraft(salesId, 2500, null),
            ]);
        var post = await new PostingService(session).PostManualAsync(draft);
        Assert.True(post.Success);

        using var exported = new MemoryStream();
        await JsonExporter.ExportBookAsync(session, exported);
        exported.Position = 0;

        using var document = await JsonDocument.ParseAsync(exported);
        var root = document.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());

        var book = root.GetProperty("book");
        Assert.Equal("Test Books", book.GetProperty("name").GetString());
        Assert.Equal("USD", book.GetProperty("baseCurrency").GetString());

        var accounts = root.GetProperty("accounts");
        Assert.Equal(2, accounts.GetArrayLength());
        var codes = accounts.EnumerateArray()
            .Select(account => account.GetProperty("code").GetString())
            .ToList();
        Assert.Contains("1000", codes);
        Assert.Contains("4000", codes);

        var vouchers = root.GetProperty("vouchers");
        Assert.Equal(1, vouchers.GetArrayLength());
        var voucher = vouchers[0];
        Assert.Equal("Journal", voucher.GetProperty("type").GetString());
        Assert.Equal("2026-01-15", voucher.GetProperty("date").GetString());
        var lines = voucher.GetProperty("lines");
        Assert.Equal(2, lines.GetArrayLength());
        Assert.Equal(
            0,
            lines.EnumerateArray().Sum(line => line.GetProperty("amountMinor").GetInt64()));

        // Every exported identifier is a stable UUID.
        Assert.True(Guid.TryParse(voucher.GetProperty("id").GetString(), out _));
        foreach (var account in accounts.EnumerateArray())
        {
            Assert.True(Guid.TryParse(account.GetProperty("id").GetString(), out _));
        }
    }

    [Fact]
    public async Task Json_export_is_deterministic()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());

        var repository = new AccountRepository(session);
        var cashId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var capitalId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "3000", "Capital", AccountType.Equity, false, true, null))).Id;

        var draft = new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2025, 12, 31),
            "Opening balances",
            null,
            [
                new VoucherLineDraft(cashId, -10000, null),
                new VoucherLineDraft(capitalId, 10000, null),
            ]);
        var post = await new PostingService(session).PostOpeningAsync(draft);
        Assert.True(post.Success);

        using var first = new MemoryStream();
        await JsonExporter.ExportBookAsync(session, first);
        using var second = new MemoryStream();
        await JsonExporter.ExportBookAsync(session, second);

        Assert.Equal(
            Convert.ToBase64String(first.ToArray()),
            Convert.ToBase64String(second.ToArray()));
    }
}
