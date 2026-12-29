using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Reports;

namespace TheBook.Reports.Tests;

public sealed class BillOutstandingReportBuilderTests
{
    private static readonly Guid CustZ = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid CustA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid CustZero = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid Supp1 = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    [Fact]
    public void EmptyInputs_ProduceZeroReport()
    {
        var report = BillOutstandingReportBuilder.Build(
            [],
            [],
            [],
            new BillOutstandingFilter(new(2026, 6, 30)));

        Assert.Empty(report.Accounts);
        Assert.Equal(0, report.OpenBillsTotalMinor);
        Assert.Equal(0, report.OnAccountTotalMinor);
        Assert.Equal(0, report.NetOutstandingTotalMinor);
        Assert.Equal(BillAgeingTotals.Zero, report.AgeingTotals);
    }

    [Fact]
    public void Build_OrdersDeterministically_ComputesAgeingTotals_AndFiltersByTypeAndBucket()
    {
        var asOf = new DateOnly(2026, 6, 30);
        var accounts = new[]
        {
            new BillAccountInfo(CustZ, "1202", "Zed Retail", AccountType.Asset),
            new BillAccountInfo(CustA, "1201", "Alpha Corp", AccountType.Asset),
            new BillAccountInfo(CustZero, "1203", "Zero Customer", AccountType.Asset),
            new BillAccountInfo(Supp1, "2101", "Beta Supplies", AccountType.Liability)
        };

        var bA1 = Guid.NewGuid();
        var bA2 = Guid.NewGuid();
        var bS1 = Guid.NewGuid();
        var bills = new[]
        {
            new BillInfo(bA1, CustA, "INV-1", new(2026, 3, 1), new(2026, 3, 15), -1000), // 107d (90+)
            new BillInfo(bA2, CustA, "INV-2", new(2026, 6, 20), new(2026, 7, 15), -400), // Not Due
            new BillInfo(bS1, Supp1, "BILL-1", new(2026, 5, 1), new(2026, 5, 15), 800)   // 46d (31-60)
        };

        var allocs = new[]
        {
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), CustA, new(2026, 3, 1), BillAllocationType.NewRef, -1000, bA1),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), CustA, new(2026, 6, 20), BillAllocationType.NewRef, -400, bA2),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), CustZ, new(2026, 6, 1), BillAllocationType.OnAccount, 250, null),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Supp1, new(2026, 5, 1), BillAllocationType.NewRef, 800, bS1)
        };

        // Receivables only (Asset)
        var receivables = BillOutstandingReportBuilder.Build(
            accounts,
            bills,
            allocs,
            new BillOutstandingFilter(asOf, AccountType: AccountType.Asset));

        Assert.Equal(["1201", "1202"], receivables.Accounts.Select(a => a.AccountCode).ToArray());
        Assert.Equal(-1400, receivables.OpenBillsTotalMinor);
        Assert.Equal(250, receivables.OnAccountTotalMinor);
        Assert.Equal(-1150, receivables.NetOutstandingTotalMinor);
        Assert.Equal(-400, receivables.AgeingTotals.NotDueMinor);
        Assert.Equal(-1000, receivables.AgeingTotals.Over90DaysMinor);
        Assert.Equal(receivables.OpenBillsTotalMinor, receivables.AgeingTotals.TotalMinor);

        // Bucket filter: only 90+ overdue bills
        var over90 = BillOutstandingReportBuilder.Build(
            accounts,
            bills,
            allocs,
            new BillOutstandingFilter(asOf, AccountType: AccountType.Asset, Bucket: BillAgeingBucket.Over90Days));

        var onlyAlpha = Assert.Single(over90.Accounts);
        Assert.Equal("1201", onlyAlpha.AccountCode);
        Assert.Equal(-1000, onlyAlpha.OpenBillsTotalMinor);
        Assert.Equal(-1000, over90.AgeingTotals.Over90DaysMinor);

        // Payables only (Liability)
        var payables = BillOutstandingReportBuilder.Build(
            accounts,
            bills,
            allocs,
            new BillOutstandingFilter(asOf, AccountType: AccountType.Liability));

        var onlySupp = Assert.Single(payables.Accounts);
        Assert.Equal("2101", onlySupp.AccountCode);
        Assert.Equal(800, onlySupp.Ageing.Days31To60Minor);
        Assert.Equal(800, payables.NetOutstandingTotalMinor);
    }

    [Fact]
    public void Unreconciled_ledger_closings_are_surfaced_and_net_outstanding_ties_to_ledger()
    {
        var asOf = new DateOnly(2026, 6, 30);
        var accounts = new[]
        {
            new BillAccountInfo(CustA, "1201", "Alpha Corp", AccountType.Asset),
        };
        var billId = Guid.NewGuid();
        var bills = new[]
        {
            new BillInfo(billId, CustA, "INV-1", new(2026, 6, 1), new(2026, 6, 15), -1000),
        };
        var allocations = new[]
        {
            new BillAllocationEntry(
                Guid.NewGuid(), Guid.NewGuid(), CustA, new(2026, 6, 1),
                BillAllocationType.NewRef, -1000, billId),
        };
        var ledgerClosings = new Dictionary<Guid, long> { [CustA] = -600 };

        var report = BillOutstandingReportBuilder.Build(
            accounts,
            bills,
            allocations,
            new BillOutstandingFilter(asOf),
            ledgerClosings);

        var row = Assert.Single(report.Accounts);
        Assert.Equal(-1000, row.OpenBillsTotalMinor);
        Assert.Equal(0, row.OnAccountMinor);
        Assert.Equal(400, row.UnreconciledMinor);
        Assert.Equal(-600, row.NetOutstandingMinor);
        Assert.Equal(-600, row.LedgerClosingMinor);
        Assert.Equal(400, report.UnreconciledTotalMinor);
        Assert.Equal(-600, report.NetOutstandingTotalMinor);
    }

    [Fact]
    public void DuplicateAccountId_ThrowsInvalidOperation()
    {
        var acc = new BillAccountInfo(CustA, "1201", "Alpha", AccountType.Asset);
        Assert.Throws<InvalidOperationException>(() =>
            BillOutstandingReportBuilder.Build([acc, acc], [], [], new BillOutstandingFilter(new(2026, 6, 30))));
    }
}
