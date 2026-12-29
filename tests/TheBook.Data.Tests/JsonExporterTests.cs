using System.Text.Json;
using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Core.CostCentres;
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

        Assert.Equal(5, root.GetProperty("schemaVersion").GetInt32());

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
    public async Task Json_export_includes_fx_fields_for_foreign_and_base_lines()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new AccountRepository(session);
        var cashId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var salesId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;
        await new BookFeaturesRepository(session).SetAsync(BookFeatures.Default with { FxEnabled = true });

        var post = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 1, 16),
            "Foreign sale",
            "FX-1",
            [
                new VoucherLineDraft(cashId, -110000, "USD received", "EUR", "1.10", -100000, 2),
                new VoucherLineDraft(salesId, 110000, null),
            ]));
        Assert.True(post.Success, string.Join(" ", post.Errors));

        using var exported = new MemoryStream();
        await JsonExporter.ExportBookAsync(session, exported);
        exported.Position = 0;
        using var document = await JsonDocument.ParseAsync(exported);
        var root = document.RootElement;

        Assert.Equal(5, root.GetProperty("schemaVersion").GetInt32());
        var lines = root.GetProperty("vouchers")[0].GetProperty("lines");
        var foreign = lines.EnumerateArray().Single(line => line.GetProperty("currencyCode").GetString() == "EUR");
        Assert.Equal(-110000, foreign.GetProperty("amountMinor").GetInt64());
        Assert.Equal("1.10", foreign.GetProperty("fxRate").GetString());
        Assert.Equal(-100000, foreign.GetProperty("fxAmountMinor").GetInt64());
        Assert.Equal(2, foreign.GetProperty("fxScale").GetInt32());

        var baseline = lines.EnumerateArray().Single(line => line.GetProperty("currencyCode").GetString() == "USD");
        Assert.Equal(JsonValueKind.Null, baseline.GetProperty("fxRate").ValueKind);
        Assert.Equal(JsonValueKind.Null, baseline.GetProperty("fxAmountMinor").ValueKind);
        Assert.Equal(JsonValueKind.Null, baseline.GetProperty("fxScale").ValueKind);
    }

    [Fact]
    public async Task Json_export_includes_cost_categories_centres_and_line_allocations()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var accounts = new AccountRepository(session);
        var cashId = (await accounts.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var rentId = (await accounts.InsertAsync(
            new Account(Guid.NewGuid(), null, "5000", "Rent", AccountType.Expense, false, true, null))).Id;

        var costCentres = new CostCentreRepository(session);
        var category = (await costCentres.EnsurePrimaryCategoryAsync()).Id;
        var north = (await costCentres.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, null, "North", "N", false, true, 1))).Value!;
        var south = (await costCentres.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, null, "South", "S", false, true, 2))).Value!;
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { CostCentresEnabled = true });

        var post = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 1, 17),
            "Rent split",
            "CC-1",
            [
                new VoucherLineDraft(
                    rentId,
                    -1000,
                    null,
                    CostAllocations:
                    [
                        new CostCentreAllocationInput(north.Id, -600),
                        new CostCentreAllocationInput(south.Id, -400),
                    ]),
                new VoucherLineDraft(cashId, 1000, null),
            ]));
        Assert.True(post.Success, string.Join(" ", post.Errors));

        using var exported = new MemoryStream();
        await JsonExporter.ExportBookAsync(session, exported);
        exported.Position = 0;
        using var document = await JsonDocument.ParseAsync(exported);
        var root = document.RootElement;

        var categories = root.GetProperty("costCategories");
        Assert.Equal(1, categories.GetArrayLength());
        Assert.Equal("Primary Cost Category", categories[0].GetProperty("name").GetString());

        var centres = root.GetProperty("costCentres");
        Assert.Equal(2, centres.GetArrayLength());
        Assert.Contains(
            centres.EnumerateArray(),
            centre => centre.GetProperty("name").GetString() == "North"
                      && centre.GetProperty("code").GetString() == "N");

        var lines = root.GetProperty("vouchers")[0].GetProperty("lines");
        var allocatedLine = lines.EnumerateArray()
            .Single(line => line.GetProperty("accountId").GetString() == rentId.ToString("N"));
        var allocations = allocatedLine.GetProperty("costAllocations");
        Assert.Equal(2, allocations.GetArrayLength());
        Assert.Equal(-600, allocations[0].GetProperty("amountMinor").GetInt64());
        Assert.Equal(-400, allocations[1].GetProperty("amountMinor").GetInt64());
        Assert.Equal(0, allocations[0].GetProperty("sortOrder").GetInt32());
        Assert.Equal(1, allocations[1].GetProperty("sortOrder").GetInt32());

        var unallocatedLine = lines.EnumerateArray()
            .Single(line => line.GetProperty("accountId").GetString() == cashId.ToString("N"));
        Assert.Equal(0, unallocatedLine.GetProperty("costAllocations").GetArrayLength());
    }

    [Fact]
    public async Task Json_export_includes_bill_wise_accounts_bills_and_line_allocations()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var accounts = new AccountRepository(session);
        var cashId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var customerId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1200", "Customers", AccountType.Asset, false, true, null,
            IsBillWise: true))).Id;
        var salesId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { BillByBillEnabled = true });

        var posting = new PostingService(session);
        var invoice = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 1, 20),
            "Credit sale",
            "INV-1",
            [
                new VoucherLineDraft(
                    customerId, -1000, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef,
                            -1000,
                            NewBillNumber: "INV-1",
                            NewBillDate: new DateOnly(2026, 1, 20),
                            NewDueDate: new DateOnly(2026, 2, 19)),
                    ]),
                new VoucherLineDraft(salesId, 1000, null),
            ]));
        Assert.True(invoice.Success, string.Join(" ", invoice.Errors));
        var billId = invoice.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;

        var settlement = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Receipt,
            new DateOnly(2026, 1, 25),
            "Part payment",
            null,
            [
                new VoucherLineDraft(cashId, -400, null),
                new VoucherLineDraft(
                    customerId, 400, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.AgainstRef, 400, BillId: billId),
                    ]),
            ]));
        Assert.True(settlement.Success, string.Join(" ", settlement.Errors));

        var onAccount = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Receipt,
            new DateOnly(2026, 1, 26),
            "Advance received",
            null,
            [
                new VoucherLineDraft(cashId, -100, null),
                new VoucherLineDraft(
                    customerId, 100, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(BillAllocationType.OnAccount, 100),
                    ]),
            ]));
        Assert.True(onAccount.Success, string.Join(" ", onAccount.Errors));

        using var exported = new MemoryStream();
        await JsonExporter.ExportBookAsync(session, exported);
        exported.Position = 0;
        using var document = await JsonDocument.ParseAsync(exported);
        var root = document.RootElement;

        Assert.Equal(5, root.GetProperty("schemaVersion").GetInt32());

        var accountArray = root.GetProperty("accounts");
        var customerJson = accountArray.EnumerateArray()
            .Single(account => account.GetProperty("code").GetString() == "1200");
        Assert.True(customerJson.GetProperty("isBillWise").GetBoolean());
        var cashJson = accountArray.EnumerateArray()
            .Single(account => account.GetProperty("code").GetString() == "1000");
        Assert.False(cashJson.GetProperty("isBillWise").GetBoolean());

        var bills = root.GetProperty("bills");
        Assert.Equal(1, bills.GetArrayLength());
        var bill = bills[0];
        Assert.Equal(billId.ToString("N"), bill.GetProperty("id").GetString());
        Assert.Equal(customerId.ToString("N"), bill.GetProperty("accountId").GetString());
        Assert.Equal("INV-1", bill.GetProperty("billNumber").GetString());
        Assert.Equal("2026-01-20", bill.GetProperty("billDate").GetString());
        Assert.Equal("2026-02-19", bill.GetProperty("dueDate").GetString());
        Assert.Equal(-1000, bill.GetProperty("originalAmountMinor").GetInt64());

        var vouchers = root.GetProperty("vouchers");
        var invoiceLine = vouchers.EnumerateArray()
            .Single(v => v.GetProperty("reference").GetString() == "INV-1")
            .GetProperty("lines").EnumerateArray()
            .Single(line => line.GetProperty("accountId").GetString() == customerId.ToString("N"));
        var newRef = invoiceLine.GetProperty("billAllocations");
        Assert.Equal(1, newRef.GetArrayLength());
        Assert.Equal("NewRef", newRef[0].GetProperty("allocationType").GetString());
        Assert.Equal(-1000, newRef[0].GetProperty("amountMinor").GetInt64());
        Assert.Equal(billId.ToString("N"), newRef[0].GetProperty("billId").GetString());
        Assert.Equal(0, newRef[0].GetProperty("sortOrder").GetInt32());

        var settlementLine = vouchers.EnumerateArray()
            .Single(v => v.GetProperty("narration").GetString() == "Part payment")
            .GetProperty("lines").EnumerateArray()
            .Single(line => line.GetProperty("accountId").GetString() == customerId.ToString("N"));
        var againstRef = settlementLine.GetProperty("billAllocations");
        Assert.Equal("AgainstRef", againstRef[0].GetProperty("allocationType").GetString());
        Assert.Equal(400, againstRef[0].GetProperty("amountMinor").GetInt64());
        Assert.Equal(billId.ToString("N"), againstRef[0].GetProperty("billId").GetString());

        var onAccountLine = vouchers.EnumerateArray()
            .Single(v => v.GetProperty("narration").GetString() == "Advance received")
            .GetProperty("lines").EnumerateArray()
            .Single(line => line.GetProperty("accountId").GetString() == customerId.ToString("N"));
        var onAccountAllocations = onAccountLine.GetProperty("billAllocations");
        Assert.Equal("OnAccount", onAccountAllocations[0].GetProperty("allocationType").GetString());
        Assert.Equal(JsonValueKind.Null, onAccountAllocations[0].GetProperty("billId").ValueKind);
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
