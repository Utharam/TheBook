using Dapper;
using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class BillOutstandingServiceTests : ReportTestBase
{
    private sealed class Book(
        BookSession session,
        Guid cashId,
        Guid salesId,
        Guid purchasesId,
        Guid customerId,
        Guid supplierId) : IAsyncDisposable
    {
        public BookSession Session { get; } = session;
        public Guid CashId { get; } = cashId;
        public Guid SalesId { get; } = salesId;
        public Guid PurchasesId { get; } = purchasesId;
        public Guid CustomerId { get; } = customerId;
        public Guid SupplierId { get; } = supplierId;

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    private static async Task<Book> CreateBookAsync(string path)
    {
        var session = await BookSession.CreateAsync(path, Settings());
        var cashId = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var salesId = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));
        var purchasesId = await InsertAsync(session, NewAccount("5000", "Purchases", AccountType.Expense));
        var customerId = (await new AccountRepository(session).InsertAsync(new Account(
            Guid.NewGuid(), null, "1200", "Customers", AccountType.Asset, false, true, null,
            IsBillWise: true))).Id;
        var supplierId = (await new AccountRepository(session).InsertAsync(new Account(
            Guid.NewGuid(), null, "2100", "Suppliers", AccountType.Liability, false, true, null,
            IsBillWise: true))).Id;
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { BillByBillEnabled = true });
        return new Book(session, cashId, salesId, purchasesId, customerId, supplierId);
    }

    private static async Task<Voucher> PostInvoiceAsync(
        Book book,
        DateOnly date,
        long amount,
        string number,
        DateOnly? dueDate = null)
    {
        var result = await new PostingService(book.Session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            date,
            $"Invoice {number}",
            number,
            [
                new VoucherLineDraft(
                    book.CustomerId, -amount, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef, -amount,
                            NewBillNumber: number,
                            NewBillDate: date,
                            NewDueDate: dueDate),
                    ]),
                new VoucherLineDraft(book.SalesId, amount, null),
            ]));
        Assert.True(result.Success, string.Join(" ", result.Errors));
        return result.Voucher!;
    }

    private static async Task<Voucher> PostReceiptAsync(
        Book book,
        DateOnly date,
        long amount,
        params BillAllocationInput[] allocations)
    {
        var result = await new PostingService(book.Session).PostManualAsync(new VoucherDraft(
            VoucherType.Receipt,
            date,
            "Receipt",
            null,
            [
                new VoucherLineDraft(book.CashId, -amount, null),
                new VoucherLineDraft(book.CustomerId, amount, null, BillAllocations: allocations),
            ]));
        Assert.True(result.Success, string.Join(" ", result.Errors));
        return result.Voucher!;
    }

    private static async Task<Voucher> PostPurchaseAsync(
        Book book,
        DateOnly date,
        long amount,
        string number,
        DateOnly? dueDate = null)
    {
        var result = await new PostingService(book.Session).PostManualAsync(new VoucherDraft(
            VoucherType.Purchase,
            date,
            $"Purchase {number}",
            number,
            [
                new VoucherLineDraft(book.PurchasesId, -amount, null),
                new VoucherLineDraft(
                    book.SupplierId, amount, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef, amount,
                            NewBillNumber: number,
                            NewBillDate: date,
                            NewDueDate: dueDate),
                    ]),
            ]));
        Assert.True(result.Success, string.Join(" ", result.Errors));
        return result.Voucher!;
    }

    private static Task<Voucher> PostPaymentAsync(
        Book book,
        DateOnly date,
        long amount,
        Guid billId)
    {
        return PostVoucherAsync(book.Session, new VoucherDraft(
            VoucherType.Payment,
            date,
            "Payment",
            null,
            [
                new VoucherLineDraft(
                    book.SupplierId, -amount, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.AgainstRef, -amount, BillId: billId),
                    ]),
                new VoucherLineDraft(book.CashId, amount, null),
            ]));
    }

    private static async Task<Voucher> PostVoucherAsync(BookSession session, VoucherDraft draft)
    {
        var result = await new PostingService(session).PostManualAsync(draft);
        Assert.True(result.Success, string.Join(" ", result.Errors));
        return result.Voucher!;
    }

    private static async Task<long> LedgerClosingAsync(
        BookSession session, Guid accountId, DateOnly asOf)
    {
        return await session.Connection.ExecuteScalarAsync<long>(
            """
            SELECT COALESCE(SUM(l.amount_minor), 0)
            FROM voucher_lines l
            INNER JOIN vouchers v ON v.id = l.voucher_id
            WHERE l.account_id = @accountId AND v.date <= @asOf;
            """,
            new
            {
                accountId = accountId.ToString("N"),
                asOf = asOf.ToString("yyyy-MM-dd"),
            });
    }

    [Fact]
    public async Task Empty_book_produces_empty_zero_report()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var report = await new BillOutstandingService().BuildAsync(
            session, new DateOnly(2026, 4, 30));

        Assert.Equal(new DateOnly(2026, 4, 30), report.AsOf);
        Assert.Empty(report.Accounts);
        Assert.Equal(0, report.OpenBillsTotalMinor);
        Assert.Equal(0, report.OnAccountTotalMinor);
        Assert.Equal(0, report.NetOutstandingTotalMinor);
        Assert.Equal(BillAgeingTotals.Zero, report.AgeingTotals);
    }

    [Fact]
    public async Task Receivables_and_payables_tie_out_to_ledger_closing_and_filter_by_type()
    {
        await using var book = await CreateBookAsync(TempBook());
        var invoice1 = await PostInvoiceAsync(
            book, new DateOnly(2026, 4, 5), 1000, "INV-1", new DateOnly(2026, 5, 5));
        await PostInvoiceAsync(
            book, new DateOnly(2026, 4, 10), 400, "INV-2", new DateOnly(2026, 4, 20));
        var billId1 = invoice1.Lines[0].BillAllocations!.Single().BillId!.Value;
        await PostReceiptAsync(
            book,
            new DateOnly(2026, 4, 15),
            300,
            new BillAllocationInput(BillAllocationType.AgainstRef, 300, BillId: billId1));
        await PostReceiptAsync(
            book,
            new DateOnly(2026, 4, 16),
            100,
            new BillAllocationInput(BillAllocationType.OnAccount, 100));

        var purchase = await PostPurchaseAsync(
            book, new DateOnly(2026, 4, 5), 800, "BILL-1", new DateOnly(2026, 4, 30));
        var purchaseBillId = purchase.Lines[1].BillAllocations!.Single().BillId!.Value;
        await PostPaymentAsync(book, new DateOnly(2026, 4, 20), 300, purchaseBillId);

        var asOf = new DateOnly(2026, 4, 30);
        var report = await new BillOutstandingService().BuildAsync(book.Session, asOf);

        Assert.Equal(2, report.Accounts.Count);
        var customer = report.Accounts.Single(row => row.AccountId == book.CustomerId);
        Assert.Equal("1200", customer.AccountCode);
        Assert.Equal(-1100, customer.OpenBillsTotalMinor);
        Assert.Equal(100, customer.OnAccountMinor);
        Assert.Equal(-1000, customer.NetOutstandingMinor);
        Assert.Equal(-700, customer.Ageing.NotDueMinor);
        Assert.Equal(-400, customer.Ageing.Days0To30Minor);
        Assert.Equal(customer.OpenBillsTotalMinor, customer.Ageing.TotalMinor);
        var customerBills = customer.Bills;
        Assert.Equal(["INV-2", "INV-1"], customerBills.Select(b => b.BillNumber).ToList());
        Assert.Equal([-400L, -700L], customerBills.Select(b => b.OpenBalanceMinor).ToList());
        Assert.Equal([0L, 300L], customerBills.Select(b => b.SettledAmountMinor).ToList());
        Assert.Equal(
            [BillAgeingBucket.Days0To30, BillAgeingBucket.NotDue],
            customerBills.Select(b => b.AgeingBucket).ToList());

        var supplier = report.Accounts.Single(row => row.AccountId == book.SupplierId);
        Assert.Equal("2100", supplier.AccountCode);
        Assert.Equal(500, supplier.OpenBillsTotalMinor);
        Assert.Equal(0, supplier.OnAccountMinor);
        Assert.Equal(500, supplier.NetOutstandingMinor);
        Assert.Equal(500, supplier.Ageing.Days0To30Minor);

        Assert.Equal(-600, report.OpenBillsTotalMinor);
        Assert.Equal(100, report.OnAccountTotalMinor);
        Assert.Equal(-500, report.NetOutstandingTotalMinor);
        Assert.Equal(report.OpenBillsTotalMinor, report.AgeingTotals.TotalMinor);
        Assert.Equal(
            report.OpenBillsTotalMinor + report.OnAccountTotalMinor,
            report.NetOutstandingTotalMinor);

        // Ledger closing for every bill-wise account equals the bill report's
        // open bills plus unbucketed On Account balance.
        var closingCustomer = await LedgerClosingAsync(book.Session, book.CustomerId, asOf);
        var closingSupplier = await LedgerClosingAsync(book.Session, book.SupplierId, asOf);
        Assert.Equal(closingCustomer, customer.NetOutstandingMinor);
        Assert.Equal(closingSupplier, supplier.NetOutstandingMinor);
        Assert.Equal(
            closingCustomer + closingSupplier,
            report.NetOutstandingTotalMinor);

        var receivables = await new BillOutstandingService().BuildAsync(
            book.Session, asOf, new BillOutstandingFilter(asOf, AccountType: AccountType.Asset));
        var onlyCustomer = Assert.Single(receivables.Accounts);
        Assert.Equal(book.CustomerId, onlyCustomer.AccountId);
        Assert.Equal(-1000, receivables.NetOutstandingTotalMinor);
        Assert.Equal(-1100, receivables.OpenBillsTotalMinor);
        Assert.Equal(100, receivables.OnAccountTotalMinor);

        var payables = await new BillOutstandingService().BuildAsync(
            book.Session, asOf, new BillOutstandingFilter(asOf, AccountType: AccountType.Liability));
        var onlySupplier = Assert.Single(payables.Accounts);
        Assert.Equal(book.SupplierId, onlySupplier.AccountId);
        Assert.Equal(500, payables.NetOutstandingTotalMinor);

        var notDue = await new BillOutstandingService().BuildAsync(
            book.Session, asOf, new BillOutstandingFilter(asOf, Bucket: BillAgeingBucket.NotDue));
        var bucketCustomer = Assert.Single(notDue.Accounts);
        Assert.Equal(book.CustomerId, bucketCustomer.AccountId);
        var onlyNotDue = Assert.Single(bucketCustomer.Bills);
        Assert.Equal("INV-1", onlyNotDue.BillNumber);
        Assert.Equal(-700, bucketCustomer.OpenBillsTotalMinor);
        Assert.Equal(-700, notDue.OpenBillsTotalMinor);
        Assert.Equal(100, notDue.OnAccountTotalMinor);
    }

    [Fact]
    public async Task Historical_as_of_excludes_later_allocations_and_bills()
    {
        await using var book = await CreateBookAsync(TempBook());
        var invoice1 = await PostInvoiceAsync(
            book, new DateOnly(2026, 4, 5), 1000, "INV-1", new DateOnly(2026, 5, 5));
        var billId1 = invoice1.Lines[0].BillAllocations!.Single().BillId!.Value;
        await PostReceiptAsync(
            book,
            new DateOnly(2026, 4, 15),
            400,
            new BillAllocationInput(BillAllocationType.AgainstRef, 400, BillId: billId1));
        await PostInvoiceAsync(
            book, new DateOnly(2026, 4, 20), 600, "INV-2", new DateOnly(2026, 5, 20));
        await PostReceiptAsync(
            book,
            new DateOnly(2026, 4, 18),
            200,
            new BillAllocationInput(BillAllocationType.OnAccount, 200));

        var service = new BillOutstandingService();

        var april10 = await service.BuildAsync(book.Session, new DateOnly(2026, 4, 10));
        var row10 = Assert.Single(april10.Accounts);
        Assert.Equal([-1000L], row10.Bills.Select(b => b.OpenBalanceMinor).ToList());
        Assert.Equal(0, april10.OnAccountTotalMinor);
        Assert.Equal(-1000, april10.NetOutstandingTotalMinor);

        var april15 = await service.BuildAsync(book.Session, new DateOnly(2026, 4, 15));
        var row15 = Assert.Single(april15.Accounts);
        Assert.Equal([-600L], row15.Bills.Select(b => b.OpenBalanceMinor).ToList());
        Assert.Equal(-600, april15.NetOutstandingTotalMinor);
        Assert.Equal(await LedgerClosingAsync(book.Session, book.CustomerId, new DateOnly(2026, 4, 15)),
            april15.NetOutstandingTotalMinor);

        var april18 = await service.BuildAsync(
            book.Session, new DateOnly(2026, 4, 18),
            new BillOutstandingFilter(new DateOnly(2026, 1, 1)));
        Assert.Equal(new DateOnly(2026, 4, 18), april18.AsOf);
        var row18 = Assert.Single(april18.Accounts);
        Assert.Equal(-600, row18.OpenBillsTotalMinor);
        Assert.Equal(200, row18.OnAccountMinor);
        Assert.Equal(-400, april18.NetOutstandingTotalMinor);
        Assert.Equal(await LedgerClosingAsync(book.Session, book.CustomerId, new DateOnly(2026, 4, 18)),
            april18.NetOutstandingTotalMinor);

        var april20 = await service.BuildAsync(book.Session, new DateOnly(2026, 4, 20));
        var row20 = Assert.Single(april20.Accounts);
        Assert.Equal(["INV-1", "INV-2"], row20.Bills.Select(b => b.BillNumber).ToList());
        Assert.Equal([-600L, -600L], row20.Bills.Select(b => b.OpenBalanceMinor).ToList());
        Assert.Equal(200, april20.OnAccountTotalMinor);
        Assert.Equal(-1000, april20.NetOutstandingTotalMinor);
        Assert.Equal(await LedgerClosingAsync(book.Session, book.CustomerId, new DateOnly(2026, 4, 20)),
            april20.NetOutstandingTotalMinor);
    }

    [Fact]
    public async Task Include_settled_shows_zero_open_bills_and_empty_accounts()
    {
        await using var book = await CreateBookAsync(TempBook());
        var invoice = await PostInvoiceAsync(
            book, new DateOnly(2026, 4, 5), 500, "INV-1", new DateOnly(2026, 4, 15));
        var billId = invoice.Lines[0].BillAllocations!.Single().BillId!.Value;
        await PostReceiptAsync(
            book,
            new DateOnly(2026, 4, 6),
            500,
            new BillAllocationInput(BillAllocationType.AgainstRef, 500, BillId: billId));

        var service = new BillOutstandingService();
        var asOf = new DateOnly(2026, 4, 30);
        var defaultReport = await service.BuildAsync(book.Session, asOf);
        Assert.Empty(defaultReport.Accounts);

        var withSettled = await service.BuildAsync(
            book.Session,
            asOf,
            new BillOutstandingFilter(asOf, IncludeSettled: true));
        Assert.Equal(5, withSettled.Accounts.Count);
        var customer = withSettled.Accounts.Single(row => row.AccountId == book.CustomerId);
        var settledBill = Assert.Single(customer.Bills);
        Assert.Equal("INV-1", settledBill.BillNumber);
        Assert.Equal(0, settledBill.OpenBalanceMinor);
        Assert.Equal(500, settledBill.SettledAmountMinor);
        Assert.Equal(-500, settledBill.OriginalAmountMinor);
        Assert.Equal(BillAgeingBucket.Days0To30, settledBill.AgeingBucket);
        Assert.Equal(0, customer.OpenBillsTotalMinor);
        Assert.Equal(0, customer.NetOutstandingMinor);
        Assert.Equal(0, withSettled.NetOutstandingTotalMinor);
    }

    [Fact]
    public async Task Customer_advance_new_ref_is_included_and_ties_out()
    {
        await using var book = await CreateBookAsync(TempBook());
        await PostReceiptAsync(
            book,
            new DateOnly(2026, 4, 5),
            300,
            new BillAllocationInput(
                BillAllocationType.NewRef, 300,
                NewBillNumber: "ADV-1",
                NewBillDate: new DateOnly(2026, 4, 5)));

        var asOf = new DateOnly(2026, 4, 30);
        var report = await new BillOutstandingService().BuildAsync(book.Session, asOf);

        var row = Assert.Single(report.Accounts);
        Assert.Equal(book.CustomerId, row.AccountId);
        Assert.Equal(300, row.OpenBillsTotalMinor);
        Assert.Equal(0, row.OnAccountMinor);
        Assert.Equal(300, row.NetOutstandingMinor);
        var advance = Assert.Single(row.Bills);
        Assert.Equal("ADV-1", advance.BillNumber);
        Assert.Equal(300, advance.OriginalAmountMinor);
        Assert.Equal(300, advance.OpenBalanceMinor);
        Assert.Equal(await LedgerClosingAsync(book.Session, book.CustomerId, asOf),
            report.NetOutstandingTotalMinor);
    }

    [Fact]
    public async Task Plain_line_posted_while_bill_wise_is_off_surfaces_as_unreconciled_and_ties_to_ledger()
    {
        await using var book = await CreateBookAsync(TempBook());
        await PostInvoiceAsync(book, new DateOnly(2026, 4, 5), 1000, "INV-1");
        await new BookFeaturesRepository(book.Session).SetAsync(
            BookFeatures.Default with { BillByBillEnabled = false });
        var plain = await new PostingService(book.Session).PostManualAsync(new VoucherDraft(
            VoucherType.Receipt,
            new DateOnly(2026, 4, 10),
            "Plain receipt while bill-wise is off",
            null,
            [
                new VoucherLineDraft(book.CashId, -400, null),
                new VoucherLineDraft(book.CustomerId, 400, null),
            ]));
        Assert.True(plain.Success, string.Join(" ", plain.Errors));
        await new BookFeaturesRepository(book.Session).SetAsync(
            BookFeatures.Default with { BillByBillEnabled = true });

        var asOf = new DateOnly(2026, 4, 30);
        var report = await new BillOutstandingService().BuildAsync(book.Session, asOf);

        var row = Assert.Single(report.Accounts);
        Assert.Equal(book.CustomerId, row.AccountId);
        Assert.Equal(-1000, row.OpenBillsTotalMinor);
        Assert.Equal(0, row.OnAccountMinor);
        Assert.Equal(400, row.UnreconciledMinor);
        Assert.Equal(-600, row.NetOutstandingMinor);
        Assert.Equal(400, report.UnreconciledTotalMinor);
        Assert.Equal(-600, report.NetOutstandingTotalMinor);
        Assert.Equal(
            await LedgerClosingAsync(book.Session, book.CustomerId, asOf),
            report.NetOutstandingTotalMinor);
    }

    [Fact]
    public async Task Enabling_bill_wise_on_account_with_history_surfaces_unreconciled_ledger()
    {
        await using var book = await CreateBookAsync(TempBook());
        var accounts = new AccountRepository(book.Session);
        var legacyId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1300", "Legacy Customer", AccountType.Asset, false, true, null))).Id;
        var posted = await new PostingService(book.Session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "Plain legacy invoice",
            null,
            [
                new VoucherLineDraft(legacyId, -500, null),
                new VoucherLineDraft(book.SalesId, 500, null),
            ]));
        Assert.True(posted.Success, string.Join(" ", posted.Errors));
        var legacy = (await accounts.GetAsync(legacyId))!;
        await accounts.UpdateAsync(legacy with { IsBillWise = true });

        var asOf = new DateOnly(2026, 4, 30);
        var report = await new BillOutstandingService().BuildAsync(book.Session, asOf);

        var row = Assert.Single(report.Accounts);
        Assert.Equal(legacyId, row.AccountId);
        Assert.Equal(0, row.OpenBillsTotalMinor);
        Assert.Equal(0, row.OnAccountMinor);
        Assert.Equal(-500, row.UnreconciledMinor);
        Assert.Equal(-500, row.NetOutstandingMinor);
        Assert.Equal(-500, report.UnreconciledTotalMinor);
        Assert.Equal(
            await LedgerClosingAsync(book.Session, legacyId, asOf),
            row.NetOutstandingMinor);
    }
}
