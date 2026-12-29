using Dapper;
using TheBook.Core;
using TheBook.Core.Bills;

namespace TheBook.Data.Tests;

public sealed class BillPostingTests : PostingTestBase
{
    private Guid CustomerId { get; set; }
    private Guid SupplierId { get; set; }
    private Guid PurchasesId { get; set; }

    private async Task SeedBillAccountsAsync(BookSession session, bool enableBills = true)
    {
        await SeedCashAndSales(session);
        var accounts = new AccountRepository(session);
        CustomerId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1200", "Customers", AccountType.Asset, false, true, null,
            IsBillWise: true))).Id;
        SupplierId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "2100", "Suppliers", AccountType.Liability, false, true, null,
            IsBillWise: true))).Id;
        PurchasesId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "5000", "Purchases", AccountType.Expense, false, true, null))).Id;
        if (enableBills)
        {
            await EnableBillsAsync(session);
        }
    }

    private static async Task EnableBillsAsync(BookSession session, bool enabled = true) =>
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { BillByBillEnabled = enabled });

    private VoucherDraft InvoiceDraft(
        DateOnly date,
        long amount,
        string billNumber,
        DateOnly? billDate = null,
        DateOnly? dueDate = null) =>
        new(VoucherType.Journal, date, $"Invoice {billNumber}", billNumber,
        [
            new VoucherLineDraft(
                CustomerId, -amount, null,
                BillAllocations:
                [
                    new BillAllocationInput(
                        BillAllocationType.NewRef,
                        -amount,
                        NewBillNumber: billNumber,
                        NewBillDate: billDate ?? date,
                        NewDueDate: dueDate),
                ]),
            new VoucherLineDraft(SalesId, amount, null),
        ]);

    private VoucherDraft ReceiptDraft(
        DateOnly date,
        long amount,
        params BillAllocationInput[] allocations) =>
        new(VoucherType.Receipt, date, "Receipt", null,
        [
            new VoucherLineDraft(CashId, -amount, null),
            new VoucherLineDraft(
                CustomerId, amount, null, BillAllocations: allocations),
        ]);

    private VoucherDraft SupplierBillDraft(DateOnly date, long amount, string billNumber) =>
        new(VoucherType.Purchase, date, $"Purchase {billNumber}", billNumber,
        [
            new VoucherLineDraft(PurchasesId, -amount, null),
            new VoucherLineDraft(
                SupplierId, amount, null,
                BillAllocations:
                [
                    new BillAllocationInput(
                        BillAllocationType.NewRef,
                        amount,
                        NewBillNumber: billNumber,
                        NewBillDate: date),
                ]),
        ]);

    private VoucherDraft PaymentDraft(DateOnly date, long amount, Guid billId) =>
        new(VoucherType.Payment, date, "Payment", null,
        [
            new VoucherLineDraft(
                SupplierId, -amount, null,
                BillAllocations:
                [
                    new BillAllocationInput(
                        BillAllocationType.AgainstRef, -amount, BillId: billId),
                ]),
            new VoucherLineDraft(CashId, amount, null),
        ]);

    [Fact]
    public async Task Manual_new_ref_creates_bill_and_allocation_and_reloads()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var date = new DateOnly(2026, 4, 5);
        var due = new DateOnly(2026, 5, 5);

        var posted = await new PostingService(session).PostManualAsync(
            InvoiceDraft(date, 1000, "INV-1", date, due));

        Assert.True(posted.Success, string.Join(" ", posted.Errors));
        var voucher = posted.Voucher!;
        var line = voucher.Lines[0];
        Assert.NotNull(line.BillAllocations);
        var allocation = Assert.Single(line.BillAllocations!);
        Assert.Equal(BillAllocationType.NewRef, allocation.Type);
        Assert.Equal(-1000, allocation.AmountMinor);
        Assert.NotNull(allocation.BillId);
        Assert.Equal("INV-1", allocation.BillNumber);
        Assert.Equal(date, allocation.BillDate);
        Assert.Equal(due, allocation.DueDate);
        Assert.Equal(0, allocation.SortOrder);
        Assert.Null(voucher.Lines[1].BillAllocations);

        var billRow = session.Connection.QuerySingle<dynamic>(
            "SELECT * FROM bills;");
        Assert.Equal(allocation.BillId!.Value.ToString("N"), (string)billRow.id);
        Assert.Equal(CustomerId.ToString("N"), (string)billRow.account_id);
        Assert.Equal("INV-1", (string)billRow.bill_number);
        Assert.Equal("2026-04-05", (string)billRow.bill_date);
        Assert.Equal("2026-05-05", (string)billRow.due_date);
        Assert.Equal(-1000L, (long)billRow.original_amount_minor);
        Assert.Equal(line.Id.ToString("N"), (string)billRow.created_by_line_id);

        var allocationRow = session.Connection.QuerySingle<dynamic>(
            "SELECT * FROM bill_allocations;");
        Assert.Equal(line.Id.ToString("N"), (string)allocationRow.voucher_line_id);
        Assert.Equal(allocation.BillId.Value.ToString("N"), (string)allocationRow.bill_id);
        Assert.Equal("NewRef", (string)allocationRow.allocation_type);
        Assert.Equal(-1000L, (long)allocationRow.amount_minor);
        Assert.Equal(0L, (long)allocationRow.sort_order);

        var reloaded = await new VoucherRepository(session).GetAsync(voucher.Id);
        Assert.NotNull(reloaded);
        var reloadedAllocation = Assert.Single(reloaded!.Lines[0].BillAllocations!);
        Assert.Equal(allocation.Id, reloadedAllocation.Id);
        Assert.Equal(allocation.BillId, reloadedAllocation.BillId);
        Assert.Equal(allocation.Type, reloadedAllocation.Type);
        Assert.Equal(allocation.AmountMinor, reloadedAllocation.AmountMinor);
        Assert.Equal(allocation.BillNumber, reloadedAllocation.BillNumber);
        Assert.Equal(allocation.BillDate, reloadedAllocation.BillDate);
        Assert.Equal(allocation.DueDate, reloadedAllocation.DueDate);
        Assert.Equal(allocation.SortOrder, reloadedAllocation.SortOrder);

        var bill = await new BillRepository(session).GetBillAsync(allocation.BillId.Value);
        Assert.NotNull(bill);
        Assert.Equal(-1000, bill!.OpenBalanceMinor);
        Assert.Equal(0, bill.SettledAmountMinor);
        Assert.Equal("INV-1", bill.BillNumber);
        Assert.Equal("1200", bill.AccountCode);
        Assert.Equal("Customers", bill.AccountName);
        Assert.Equal(line.Id, bill.CreatedByLineId);
    }

    [Fact]
    public async Task Duplicate_new_ref_number_is_rejected_without_writing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var first = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.True(first.Success, string.Join(" ", first.Errors));

        var second = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 6), 700, "inv-1"));

        Assert.False(second.Success);
        Assert.Contains(second.Errors, e =>
            e.Contains("already exists", StringComparison.OrdinalIgnoreCase)
            && e.Contains("inv-1", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));

        var crossLine = new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 7),
            "Duplicate across lines",
            null,
            [
                new VoucherLineDraft(
                    CustomerId, -500, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef, -500,
                            NewBillNumber: "DUP-1",
                            NewBillDate: new DateOnly(2026, 4, 7)),
                    ]),
                new VoucherLineDraft(
                    CustomerId, -500, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef, -500,
                            NewBillNumber: "dup-1",
                            NewBillDate: new DateOnly(2026, 4, 7)),
                    ]),
                new VoucherLineDraft(SalesId, 1000, null),
            ]);
        var duplicateAcrossLines = await service.PostManualAsync(crossLine);

        Assert.False(duplicateAcrossLines.Success);
        Assert.Contains(duplicateAcrossLines.Errors, e =>
            e.Contains("used more than once", StringComparison.OrdinalIgnoreCase)
            && e.Contains("dup-1", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
    }

    [Fact]
    public async Task Feature_disabled_rejects_allocations_but_allows_plain_bill_wise_lines()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session, enableBills: false);
        var service = new PostingService(session);

        var withAllocations = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.False(withAllocations.Success);
        Assert.Contains(withAllocations.Errors, e =>
            e.Contains("disabled", StringComparison.OrdinalIgnoreCase));

        var plain = await service.PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "Plain bill-wise line",
            null,
            [
                new VoucherLineDraft(CustomerId, -1000, null),
                new VoucherLineDraft(SalesId, 1000, null),
            ]));
        Assert.True(plain.Success, string.Join(" ", plain.Errors));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
    }

    [Fact]
    public async Task Enabled_feature_requires_allocations_on_bill_wise_account()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);

        var missing = await service.PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "Missing allocations",
            null,
            [
                new VoucherLineDraft(CustomerId, -1000, null),
                new VoucherLineDraft(SalesId, 1000, null),
            ]));

        Assert.False(missing.Success);
        Assert.Contains(missing.Errors, e =>
            e.Contains("requires bill allocations", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
    }

    [Fact]
    public async Task Over_settlement_and_other_account_bill_are_rejected_without_writing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var invoice = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.True(invoice.Success, string.Join(" ", invoice.Errors));
        var billId = invoice.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;

        var overSettlement = await service.PostManualAsync(ReceiptDraft(
            new DateOnly(2026, 4, 6),
            1200,
            new BillAllocationInput(BillAllocationType.AgainstRef, 1200, BillId: billId)));
        Assert.False(overSettlement.Success);
        Assert.Contains(overSettlement.Errors, e =>
            e.Contains("exceeds remaining open balance", StringComparison.OrdinalIgnoreCase)
            && e.Contains("remaining open: 1000 Dr", StringComparison.Ordinal));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));

        var supplierBill = await service.PostManualAsync(
            SupplierBillDraft(new DateOnly(2026, 4, 5), 800, "BILL-1"));
        Assert.True(supplierBill.Success, string.Join(" ", supplierBill.Errors));
        var supplierBillId = supplierBill.Voucher!.Lines[1].BillAllocations!.Single().BillId!.Value;

        var wrongAccount = await service.PostManualAsync(ReceiptDraft(
            new DateOnly(2026, 4, 6),
            800,
            new BillAllocationInput(BillAllocationType.AgainstRef, 800, BillId: supplierBillId)));
        Assert.False(wrongAccount.Success);
        Assert.Contains(wrongAccount.Errors, e =>
            e.Contains("different account", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
    }

    [Fact]
    public async Task Posting_supports_on_account_and_split_against_ref_allocations()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var first = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        var second = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 400, "INV-2"));
        Assert.True(first.Success && second.Success);
        var firstBillId = first.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;
        var secondBillId = second.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;

        var receipt = await service.PostManualAsync(ReceiptDraft(
            new DateOnly(2026, 4, 6),
            1500,
            new BillAllocationInput(BillAllocationType.AgainstRef, 1000, BillId: firstBillId),
            new BillAllocationInput(BillAllocationType.AgainstRef, 400, BillId: secondBillId),
            new BillAllocationInput(BillAllocationType.OnAccount, 100)));

        Assert.True(receipt.Success, string.Join(" ", receipt.Errors));
        var reloaded = await new VoucherRepository(session).GetAsync(receipt.Voucher!.Id);
        var allocations = reloaded!.Lines[1].BillAllocations!;
        Assert.Equal(3, allocations.Count);
        Assert.Equal(
            [
                (BillAllocationType.AgainstRef, 1000L, (Guid?)firstBillId, 0),
                (BillAllocationType.AgainstRef, 400L, (Guid?)secondBillId, 1),
                (BillAllocationType.OnAccount, 100L, (Guid?)null, 2),
            ],
            allocations.Select(a => (a.Type, a.AmountMinor, a.BillId, a.SortOrder)).ToList());
        Assert.Null(allocations[2].BillNumber);
        Assert.Null(allocations[2].BillDate);
        Assert.Null(allocations[2].DueDate);

        var onAccountBillId = session.Connection.ExecuteScalar<string>(
            "SELECT bill_id FROM bill_allocations WHERE allocation_type = 'OnAccount';");
        Assert.Null(onAccountBillId);

        var repository = new BillRepository(session);
        Assert.Equal(0, (await repository.GetBillAsync(firstBillId))!.OpenBalanceMinor);
        Assert.Equal(0, (await repository.GetBillAsync(secondBillId))!.OpenBalanceMinor);
        Assert.Single(await repository.GetBillSettlementsAsync(firstBillId));
        var secondSettlement = Assert.Single(await repository.GetBillSettlementsAsync(secondBillId));
        Assert.Equal(400, secondSettlement.AmountMinor);
    }

    [Fact]
    public async Task Opening_voucher_creates_new_ref_bills_with_historical_dates()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var opening = new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening balances",
            null,
            [
                new VoucherLineDraft(
                    CustomerId, -5000, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef,
                            -5000,
                            NewBillNumber: "OPEN-1",
                            NewBillDate: new DateOnly(2025, 12, 15),
                            NewDueDate: new DateOnly(2026, 1, 15)),
                    ]),
                new VoucherLineDraft(SalesId, 5000, null),
            ]);

        var posted = await new PostingService(session).PostOpeningAsync(opening);

        Assert.True(posted.Success, string.Join(" ", posted.Errors));
        var allocation = Assert.Single(posted.Voucher!.Lines[0].BillAllocations!);
        var bill = await new BillRepository(session).GetBillAsync(
            allocation.BillId!.Value, asOf: new DateOnly(2026, 3, 31));
        Assert.NotNull(bill);
        Assert.Equal(new DateOnly(2025, 12, 15), bill!.BillDate);
        Assert.Equal(new DateOnly(2026, 1, 15), bill.DueDate);
        Assert.Equal(-5000, bill.OriginalAmountMinor);
        Assert.Equal(-5000, bill.OpenBalanceMinor);
        Assert.Equal(posted.Voucher.Lines[0].Id, bill.CreatedByLineId);
    }

    [Fact]
    public async Task Imported_drafts_persist_bill_allocations_and_reject_duplicates()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);

        var first = InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "IMP-1");
        var second = InvoiceDraft(new DateOnly(2026, 4, 6), 500, "IMP-2");
        await using (var tx = session.Connection.BeginTransaction())
        {
            var result = await service.PostImportedInTransactionAsync([first, second], tx);
            Assert.True(result.Success, string.Join(" ", result.Errors));
            await tx.CommitAsync();
        }

        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
        var imported = await new VoucherRepository(session).GetAsync(
            session.Connection.ExecuteScalar<string>(
                "SELECT id FROM vouchers WHERE reference = 'IMP-2';") is { } id
                ? Guid.ParseExact(id, "N")
                : Guid.Empty);
        Assert.NotNull(imported);
        Assert.Equal("IMP-2", imported!.Lines[0].BillAllocations!.Single().BillNumber);

        var duplicate = InvoiceDraft(new DateOnly(2026, 4, 7), 300, "imp-1");
        var other = InvoiceDraft(new DateOnly(2026, 4, 7), 200, "IMP-3");
        await using (var tx = session.Connection.BeginTransaction())
        {
            var result = await service.PostImportedInTransactionAsync([duplicate, other], tx);
            Assert.False(result.Success);
            Assert.Contains(result.Errors, e =>
                e.Contains("already exists", StringComparison.OrdinalIgnoreCase)
                && e.Contains("imp-1", StringComparison.OrdinalIgnoreCase));
            await tx.RollbackAsync();
        }

        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
    }

    [Fact]
    public async Task Supplier_purchase_and_payment_cycle_settles_bill()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var purchase = await service.PostManualAsync(
            SupplierBillDraft(new DateOnly(2026, 4, 5), 800, "BILL-1"));
        Assert.True(purchase.Success, string.Join(" ", purchase.Errors));
        var billId = purchase.Voucher!.Lines[1].BillAllocations!.Single().BillId!.Value;

        var payment = await service.PostManualAsync(
            PaymentDraft(new DateOnly(2026, 4, 6), 800, billId));

        Assert.True(payment.Success, string.Join(" ", payment.Errors));
        var bill = await new BillRepository(session).GetBillAsync(billId);
        Assert.NotNull(bill);
        Assert.Equal(0, bill!.OpenBalanceMinor);
        Assert.Equal(-800, bill.SettledAmountMinor);
        Assert.True(bill.IsSettled);
        var settlement = Assert.Single(await new BillRepository(session).GetBillSettlementsAsync(billId));
        Assert.Equal(payment.Voucher!.Number, settlement.VoucherNumber);
        Assert.Equal(-800, settlement.AmountMinor);
        Assert.Equal(BillAllocationType.AgainstRef, settlement.Type);
    }

    [Fact]
    public async Task Reversal_mirrors_new_ref_even_when_feature_is_disabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var invoice = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.True(invoice.Success, string.Join(" ", invoice.Errors));
        var billId = invoice.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;
        await EnableBillsAsync(session, enabled: false);

        var reversal = await service.ReverseAsync(
            invoice.Voucher.Id, new DateOnly(2026, 4, 6), "Duplicate entry");

        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));
        var reversalAllocation = Assert.Single(reversal.Voucher!.Lines[0].BillAllocations!);
        Assert.Equal(BillAllocationType.NewRef, reversalAllocation.Type);
        Assert.Equal(1000, reversalAllocation.AmountMinor);
        Assert.Equal(billId, reversalAllocation.BillId);
        Assert.Equal("INV-1", reversalAllocation.BillNumber);

        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
        var bill = await new BillRepository(session).GetBillAsync(billId);
        Assert.Equal(0, bill!.OpenBalanceMinor);
        Assert.True((await new VoucherRepository(session).GetAsync(invoice.Voucher.Id))!.IsReversed);
    }

    [Fact]
    public async Task Reversal_mirrors_against_ref_and_on_account_allocations()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var invoice = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.True(invoice.Success, string.Join(" ", invoice.Errors));
        var billId = invoice.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;
        var receipt = await service.PostManualAsync(ReceiptDraft(
            new DateOnly(2026, 4, 6),
            1200,
            new BillAllocationInput(BillAllocationType.AgainstRef, 1000, BillId: billId),
            new BillAllocationInput(BillAllocationType.OnAccount, 200)));
        Assert.True(receipt.Success, string.Join(" ", receipt.Errors));
        await EnableBillsAsync(session, enabled: false);

        var reversal = await service.ReverseAsync(
            receipt.Voucher!.Id, new DateOnly(2026, 4, 7), "Wrong receipt");

        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));
        var mirrored = reversal.Voucher!.Lines[1].BillAllocations!;
        Assert.Equal(
            [
                (BillAllocationType.AgainstRef, -1000L, (Guid?)billId, 0),
                (BillAllocationType.OnAccount, -200L, (Guid?)null, 1),
            ],
            mirrored.Select(a => (a.Type, a.AmountMinor, a.BillId, a.SortOrder)).ToList());
        Assert.Equal(-1000, (await new BillRepository(session).GetBillAsync(billId))!.OpenBalanceMinor);
        var onAccount = await new BillRepository(session).GetAllocationEntriesAsync(CustomerId);
        Assert.Equal(2, onAccount.Count(entry => entry.Type == BillAllocationType.OnAccount));
        Assert.Equal(0, onAccount
            .Where(entry => entry.Type == BillAllocationType.OnAccount)
            .Sum(entry => entry.AmountMinor));
    }

    [Fact]
    public async Task Reversal_refuses_settled_new_ref_then_allows_after_settlement_reversed()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var invoice = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.True(invoice.Success, string.Join(" ", invoice.Errors));
        var billId = invoice.Voucher!.Lines[0].BillAllocations!.Single().BillId!.Value;
        var settlement = await service.PostManualAsync(ReceiptDraft(
            new DateOnly(2026, 4, 6),
            400,
            new BillAllocationInput(BillAllocationType.AgainstRef, 400, BillId: billId)));
        Assert.True(settlement.Success, string.Join(" ", settlement.Errors));

        var refused = await service.ReverseAsync(
            invoice.Voucher.Id, new DateOnly(2026, 4, 7), "Duplicate invoice");

        Assert.False(refused.Success);
        Assert.Contains(refused.Errors, e =>
            e.Contains("Cannot reverse", StringComparison.Ordinal)
            && e.Contains("INV-1", StringComparison.Ordinal)
            && e.Contains(settlement.Voucher!.Number, StringComparison.Ordinal)
            && e.Contains("Reverse those settlements first.", StringComparison.Ordinal));
        Assert.False((await new VoucherRepository(session).GetAsync(invoice.Voucher.Id))!.IsReversed);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM vouchers WHERE is_reversal = 1;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
        Assert.Equal(-600, (await new BillRepository(session).GetBillAsync(billId))!.OpenBalanceMinor);

        var reverseSettlement = await service.ReverseAsync(
            settlement.Voucher!.Id, new DateOnly(2026, 4, 8), "Reverse settlement");
        Assert.True(reverseSettlement.Success, string.Join(" ", reverseSettlement.Errors));

        var reverseInvoice = await service.ReverseAsync(
            invoice.Voucher.Id, new DateOnly(2026, 4, 9), "Duplicate invoice");
        Assert.True(reverseInvoice.Success, string.Join(" ", reverseInvoice.Errors));
        Assert.True((await new VoucherRepository(session).GetAsync(invoice.Voucher.Id))!.IsReversed);
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bills;"));
        Assert.Equal(4, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM bill_allocations;"));
        Assert.Equal(0, (await new BillRepository(session).GetBillAsync(billId))!.OpenBalanceMinor);
    }

    [Fact]
    public async Task Reversal_refuses_minimum_bill_allocation_amount()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedBillAccountsAsync(session);
        var service = new PostingService(session);
        var invoice = await service.PostManualAsync(
            InvoiceDraft(new DateOnly(2026, 4, 5), 1000, "INV-1"));
        Assert.True(invoice.Success, string.Join(" ", invoice.Errors));

        session.Connection.Execute(
            "UPDATE bill_allocations SET amount_minor = @min;",
            new { min = long.MinValue });

        var reversal = await service.ReverseAsync(
            invoice.Voucher!.Id, new DateOnly(2026, 4, 6), null);

        Assert.False(reversal.Success);
        Assert.Contains(reversal.Errors, e =>
            e.Contains("minimum representable amount", StringComparison.OrdinalIgnoreCase));
        Assert.False((await new VoucherRepository(session).GetAsync(invoice.Voucher.Id))!.IsReversed);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM vouchers WHERE is_reversal = 1;"));
    }
}
