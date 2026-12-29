using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Core.Bills;

namespace TheBook.Data.Tests;

public sealed class BillRepositoryTests : BookTest
{
    private sealed record Seed(
        Guid CashId,
        Guid SalesId,
        Guid CustomerId,
        Guid FirstVoucherId,
        Guid FirstBillId,
        Guid SecondVoucherId,
        Guid SecondBillId,
        Guid ReceiptVoucherId);

    private static async Task<Seed> SeedAsync(BookSession session)
    {
        var accounts = new AccountRepository(session);
        var cashId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var salesId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;
        var customerId = (await accounts.InsertAsync(new Account(
            Guid.NewGuid(), null, "1200", "Customers", AccountType.Asset, false, true, null,
            IsBillWise: true))).Id;
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { BillByBillEnabled = true });

        var posting = new PostingService(session);
        var first = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "Invoice 1",
            "INV-1",
            [
                new VoucherLineDraft(
                    customerId, -1000, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef, -1000,
                            NewBillNumber: "INV-1",
                            NewBillDate: new DateOnly(2026, 4, 5),
                            NewDueDate: new DateOnly(2026, 5, 5)),
                    ]),
                new VoucherLineDraft(salesId, 1000, null),
            ]));
        Assert.True(first.Success, string.Join(" ", first.Errors));

        var second = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 10),
            "Invoice 2",
            "INV-2",
            [
                new VoucherLineDraft(
                    customerId, -500, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.NewRef, -500,
                            NewBillNumber: "INV-2",
                            NewBillDate: new DateOnly(2026, 4, 10),
                            NewDueDate: new DateOnly(2026, 4, 20)),
                    ]),
                new VoucherLineDraft(salesId, 500, null),
            ]));
        Assert.True(second.Success, string.Join(" ", second.Errors));

        var receipt = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Receipt,
            new DateOnly(2026, 4, 15),
            "Receipt",
            null,
            [
                new VoucherLineDraft(cashId, -900, null),
                new VoucherLineDraft(
                    customerId, 900, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(
                            BillAllocationType.AgainstRef, 400,
                            BillId: first.Voucher!.Lines[0].BillAllocations!.Single().BillId),
                        new BillAllocationInput(
                            BillAllocationType.AgainstRef, 500,
                            BillId: second.Voucher!.Lines[0].BillAllocations!.Single().BillId),
                    ]),
            ]));
        Assert.True(receipt.Success, string.Join(" ", receipt.Errors));

        return new Seed(
            cashId,
            salesId,
            customerId,
            first.Voucher.Id,
            first.Voucher.Lines[0].BillAllocations!.Single().BillId!.Value,
            second.Voucher.Id,
            second.Voucher.Lines[0].BillAllocations!.Single().BillId!.Value,
            receipt.Voucher!.Id);
    }

    [Fact]
    public async Task Derived_open_balances_filter_settled_and_respect_as_of()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var seed = await SeedAsync(session);
        var repository = new BillRepository(session);

        var open = await repository.GetBillsAsync(seed.CustomerId);
        var openBill = Assert.Single(open);
        Assert.Equal("INV-1", openBill.BillNumber);
        Assert.Equal(-600, openBill.OpenBalanceMinor);
        Assert.Equal(400, openBill.SettledAmountMinor);
        Assert.Equal("1200", openBill.AccountCode);
        Assert.Equal("Customers", openBill.AccountName);
        Assert.Equal(AccountType.Asset, openBill.AccountType);
        Assert.Equal(new DateOnly(2026, 4, 5), openBill.BillDate);
        Assert.Equal(new DateOnly(2026, 5, 5), openBill.DueDate);
        Assert.Equal(-1000, openBill.OriginalAmountMinor);
        Assert.False(openBill.IsSettled);
        Assert.Equal("INV-1", openBill.BillNumber);

        var includingSettled = await repository.GetBillsAsync(
            seed.CustomerId, includeSettled: true);
        Assert.Equal(["INV-1", "INV-2"], includingSettled.Select(b => b.BillNumber).ToList());
        Assert.Equal([-600L, 0L], includingSettled.Select(b => b.OpenBalanceMinor).ToList());
        Assert.Equal(500, includingSettled[1].SettledAmountMinor);
        Assert.True(includingSettled[1].IsSettled);

        // Before the receipt (2026-04-15) both bills are still fully open.
        var april12 = new DateOnly(2026, 4, 12);
        var historical = await repository.GetBillsAsync(
            seed.CustomerId, includeSettled: true, asOf: april12);
        Assert.Equal([-1000L, -500L], historical.Select(b => b.OpenBalanceMinor).ToList());
        Assert.Equal([0L, 0L], historical.Select(b => b.SettledAmountMinor).ToList());

        var openAtApril12 = await repository.GetOpenBillsAsync(seed.CustomerId, april12);
        Assert.Equal(2, openAtApril12.Count);
        var openAtApril16 = await repository.GetOpenBillsAsync(
            seed.CustomerId, new DateOnly(2026, 4, 16));
        var onlyFirst = Assert.Single(openAtApril16);
        Assert.Equal(seed.FirstBillId, onlyFirst.Id);
        Assert.Equal(-600, onlyFirst.OpenBalanceMinor);
        var stillOpen = Assert.Single(await repository.GetOpenBillsAsync(
            seed.CustomerId, new DateOnly(2026, 4, 21)));
        Assert.Equal(seed.FirstBillId, stillOpen.Id);
        Assert.Equal(-600, stillOpen.OpenBalanceMinor);
        Assert.Empty(await repository.GetOpenBillsAsync(
            seed.CashId, new DateOnly(2026, 4, 21)));

        var refs = await repository.GetBillRefsAsync(seed.CustomerId);
        Assert.Equal(2, refs.Count);
        Assert.Equal(-600, refs[seed.FirstBillId].OpenBalanceMinor);
        Assert.Equal(0, refs[seed.SecondBillId].OpenBalanceMinor);
        Assert.Equal("INV-1", refs[seed.FirstBillId].BillNumber);
        Assert.Equal(seed.CustomerId, refs[seed.FirstBillId].AccountId);

        var refsAtApril12 = await repository.GetBillRefsAsync(seed.CustomerId, april12);
        Assert.Equal(-1000, refsAtApril12[seed.FirstBillId].OpenBalanceMinor);
        Assert.Equal(-500, refsAtApril12[seed.SecondBillId].OpenBalanceMinor);

        var allRefs = await repository.GetAllRefsAsync();
        Assert.Equal(2, allRefs.Count);

        var single = await repository.GetBillAsync(seed.FirstBillId, april12);
        Assert.NotNull(single);
        Assert.Equal(-1000, single!.OpenBalanceMinor);
        Assert.Null(await repository.GetBillAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Voucher_and_account_allocation_queries_are_ordered_and_date_filtered()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var seed = await SeedAsync(session);
        var repository = new BillRepository(session);

        var receiptAllocations = await repository.GetBillAllocationsAsync(seed.ReceiptVoucherId);
        Assert.Equal(2, receiptAllocations.Count);
        Assert.Equal(
            [
                (BillAllocationType.AgainstRef, 400L, (Guid?)seed.FirstBillId),
                (BillAllocationType.AgainstRef, 500L, (Guid?)seed.SecondBillId),
            ],
            receiptAllocations
                .Select(a => (a.Type, a.AmountMinor, a.BillId))
                .ToList());
        Assert.All(receiptAllocations, a =>
        {
            Assert.Equal(new DateOnly(2026, 4, 15), a.VoucherDate);
            Assert.Equal(seed.CustomerId, a.AccountId);
        });

        var allCustomer = await repository.GetAllocationEntriesAsync(seed.CustomerId);
        Assert.Equal(4, allCustomer.Count);
        Assert.Equal(
            [new DateOnly(2026, 4, 5), new DateOnly(2026, 4, 10), new DateOnly(2026, 4, 15), new DateOnly(2026, 4, 15)],
            allCustomer.Select(a => a.VoucherDate).ToList());

        var beforeReceipt = await repository.GetAllocationEntriesAsync(
            seed.CustomerId, asOf: new DateOnly(2026, 4, 14));
        Assert.Equal(2, beforeReceipt.Count);
        Assert.All(beforeReceipt, entry => Assert.Equal(BillAllocationType.NewRef, entry.Type));

        var settlements = await repository.GetBillSettlementsAsync(seed.FirstBillId);
        var settlement = Assert.Single(settlements);
        Assert.Equal(seed.ReceiptVoucherId, settlement.VoucherId);
        Assert.Equal(400, settlement.AmountMinor);
        Assert.Equal(new DateOnly(2026, 4, 15), settlement.VoucherDate);
    }

    [Fact]
    public async Task On_account_allocations_have_null_bill_and_totals_are_derived()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var seed = await SeedAsync(session);
        var posting = new PostingService(session);
        var advance = await posting.PostManualAsync(new VoucherDraft(
            VoucherType.Receipt,
            new DateOnly(2026, 4, 18),
            "Advance",
            null,
            [
                new VoucherLineDraft(seed.CashId, -250, null),
                new VoucherLineDraft(
                    seed.CustomerId, 250, null,
                    BillAllocations:
                    [
                        new BillAllocationInput(BillAllocationType.OnAccount, 250),
                    ]),
            ]));
        Assert.True(advance.Success, string.Join(" ", advance.Errors));

        var repository = new BillRepository(session);
        var entries = await repository.GetAllocationEntriesAsync(
            seed.CustomerId, asOf: new DateOnly(2026, 4, 18));
        var onAccount = entries.Single(entry => entry.Type == BillAllocationType.OnAccount);
        Assert.Null(onAccount.BillId);
        Assert.Equal(250, onAccount.AmountMinor);
        Assert.Equal(
            -600,
            (await repository.GetBillAsync(seed.FirstBillId, new DateOnly(2026, 4, 18)))!.OpenBalanceMinor);
        Assert.Equal(0, (await repository.GetBillAsync(seed.SecondBillId))!.OpenBalanceMinor);
    }

    [Fact]
    public async Task Schema_enforces_bill_checks_unique_numbers_and_has_no_balance_column()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var seed = await SeedAsync(session);

        var billColumns = session.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('bills');").ToList();
        Assert.DoesNotContain("open_balance_minor", billColumns);
        Assert.DoesNotContain("balance_minor", billColumns);
        var allocationColumns = session.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('bill_allocations');").ToList();
        Assert.DoesNotContain("open_balance_minor", allocationColumns);
        Assert.DoesNotContain("balance_minor", allocationColumns);

        var lineId = session.Connection.ExecuteScalar<string>(
            "SELECT id FROM voucher_lines WHERE account_id = @accountId LIMIT 1;",
            new { accountId = seed.CustomerId.ToString("N") });

        // OnAccount must have a null bill id.
        Assert.Throws<SqliteException>(() => session.Connection.Execute(
            """
            INSERT INTO bill_allocations (id, voucher_line_id, bill_id, allocation_type, amount_minor, sort_order)
            VALUES (@id, @line, @bill, 'OnAccount', 10, 0);
            """,
            new { id = Guid.NewGuid().ToString("N"), line = lineId, bill = seed.FirstBillId.ToString("N") }));

        // NewRef and AgainstRef require a bill id.
        Assert.Throws<SqliteException>(() => session.Connection.Execute(
            """
            INSERT INTO bill_allocations (id, voucher_line_id, bill_id, allocation_type, amount_minor, sort_order)
            VALUES (@id, @line, NULL, 'NewRef', 10, 0);
            """,
            new { id = Guid.NewGuid().ToString("N"), line = lineId }));
        Assert.Throws<SqliteException>(() => session.Connection.Execute(
            """
            INSERT INTO bill_allocations (id, voucher_line_id, bill_id, allocation_type, amount_minor, sort_order)
            VALUES (@id, @line, NULL, 'AgainstRef', 10, 0);
            """,
            new { id = Guid.NewGuid().ToString("N"), line = lineId }));

        // Bill number uniqueness is case-insensitive per account.
        Assert.Throws<SqliteException>(() => session.Connection.Execute(
            """
            INSERT INTO bills (id, account_id, bill_number, bill_date, due_date,
                               original_amount_minor, created_by_line_id, created_at)
            VALUES (@id, @account, 'inv-1', '2026-04-05', NULL, -10, NULL, @now);
            """,
            new
            {
                id = Guid.NewGuid().ToString("N"),
                account = seed.CustomerId.ToString("N"),
                now = DateTimeOffset.UtcNow.ToString("O"),
            }));
    }
}
