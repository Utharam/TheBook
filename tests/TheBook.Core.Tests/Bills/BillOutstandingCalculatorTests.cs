using TheBook.Core.Bills;

namespace TheBook.Core.Tests.Bills;

public sealed class BillOutstandingCalculatorTests
{
    private static readonly Guid Acc = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid OtherAcc = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    [Theory]
    [InlineData(-10, 0, BillAgeingBucket.NotDue)]
    [InlineData(-1, 0, BillAgeingBucket.NotDue)]
    [InlineData(0, 0, BillAgeingBucket.Days0To30)]
    [InlineData(30, 30, BillAgeingBucket.Days0To30)]
    [InlineData(31, 31, BillAgeingBucket.Days31To60)]
    [InlineData(60, 60, BillAgeingBucket.Days31To60)]
    [InlineData(61, 61, BillAgeingBucket.Days61To90)]
    [InlineData(90, 90, BillAgeingBucket.Days61To90)]
    [InlineData(91, 91, BillAgeingBucket.Over90Days)]
    [InlineData(365, 365, BillAgeingBucket.Over90Days)]
    public void ClassifyAgeing_UsesInclusiveBoundaries(int daysPastDue, int expectedDays, BillAgeingBucket expectedBucket)
    {
        var due = new DateOnly(2026, 4, 1);
        var asOf = due.AddDays(daysPastDue);
        var (overdueDays, bucket) = BillOutstandingCalculator.ClassifyAgeing(asOf, due);

        Assert.Equal(expectedDays, overdueDays);
        Assert.Equal(expectedBucket, bucket);
    }

    [Fact]
    public void PartialFullSettlement_Advance_OnAccount_AndTieOutInvariant()
    {
        var asOf = new DateOnly(2026, 6, 30);
        var bPartial = Guid.NewGuid();
        var bFull = Guid.NewGuid();
        var bAdvance = Guid.NewGuid();
        var bOther = Guid.NewGuid();

        var bills = new[]
        {
            new BillInfo(bPartial, Acc, "INV-001", new(2026, 5, 1), new(2026, 5, 31), -1000), // 30d overdue (0-30)
            new BillInfo(bFull, Acc, "INV-002", new(2026, 4, 1), new(2026, 4, 15), -500),
            new BillInfo(bAdvance, Acc, "ADV-001", new(2026, 6, 20), DueDate: null, 200),    // due=billDate -> 10d (0-30)
            new BillInfo(bOther, OtherAcc, "INV-X", new(2026, 4, 1), new(2026, 4, 10), -999)
        };

        var allocs = new[]
        {
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 5, 1), BillAllocationType.NewRef, -1000, bPartial),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 5, 15), BillAllocationType.AgainstRef, 400, bPartial),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 1), BillAllocationType.NewRef, -500, bFull),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 10), BillAllocationType.AgainstRef, 500, bFull),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 6, 20), BillAllocationType.NewRef, 200, bAdvance),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 6, 25), BillAllocationType.OnAccount, 150, null),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), OtherAcc, new(2026, 4, 1), BillAllocationType.NewRef, -999, bOther)
        };

        var result = BillOutstandingCalculator.CalculateForAccount(asOf, Acc, bills, allocs);

        Assert.Equal(2, result.Bills.Count); // INV-002 settled and excluded
        var inv1 = Assert.Single(result.Bills, b => b.BillId == bPartial);
        Assert.Equal(-600, inv1.OpenBalanceMinor);
        Assert.Equal(400, inv1.SettledAmountMinor);
        Assert.Equal(30, inv1.OverdueDays);
        Assert.Equal(BillAgeingBucket.Days0To30, inv1.AgeingBucket);

        var adv = Assert.Single(result.Bills, b => b.BillId == bAdvance);
        Assert.Equal(200, adv.OpenBalanceMinor);
        Assert.Equal(new DateOnly(2026, 6, 20), adv.EffectiveDueDate);

        Assert.Equal(-400, result.OpenBillsTotalMinor);
        Assert.Equal(150, result.OnAccountMinor);
        Assert.Equal(-250, result.NetOutstandingMinor);
        Assert.Equal(result.OpenBillsTotalMinor, result.Ageing.TotalMinor);

        var sumAllAccAllocs = allocs.Where(a => a.AccountId == Acc && a.VoucherDate <= asOf).Sum(a => a.AmountMinor);
        Assert.Equal(sumAllAccAllocs, result.OpenBillsTotalMinor + result.OnAccountMinor);

        // Including settled shows INV-002 with OpenBalanceMinor == 0.
        var withSettled = BillOutstandingCalculator.CalculateForAccount(asOf, Acc, bills, allocs, includeSettled: true);
        Assert.Equal(3, withSettled.Bills.Count);
        Assert.Equal(0, withSettled.Bills.Single(b => b.BillId == bFull).OpenBalanceMinor);
    }

    [Fact]
    public void AsOfCutoff_ExcludesFutureBillsAndSettlements()
    {
        var b1 = Guid.NewGuid();
        var bFuture = Guid.NewGuid();

        var bills = new[]
        {
            new BillInfo(b1, Acc, "INV-1", new(2026, 4, 1), new(2026, 5, 1), -1000),
            new BillInfo(bFuture, Acc, "INV-2", new(2026, 6, 1), new(2026, 7, 1), -500)
        };

        var allocs = new[]
        {
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 1), BillAllocationType.NewRef, -1000, b1),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 5, 10), BillAllocationType.AgainstRef, 1000, b1),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 6, 1), BillAllocationType.NewRef, -500, bFuture),
            new BillAllocationEntry(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 6, 5), BillAllocationType.OnAccount, 250, null)
        };

        var april = BillOutstandingCalculator.CalculateForAccount(new(2026, 4, 30), Acc, bills, allocs);
        Assert.Single(april.Bills);
        Assert.Equal(-1000, april.OpenBillsTotalMinor);
        Assert.Equal(0, april.OnAccountMinor);
        Assert.Equal(BillAgeingBucket.NotDue, april.Bills[0].AgeingBucket);

        var june = BillOutstandingCalculator.CalculateForAccount(new(2026, 6, 30), Acc, bills, allocs);
        Assert.Single(june.Bills);
        Assert.Equal("INV-2", june.Bills[0].BillNumber);
        Assert.Equal(-500, june.OpenBillsTotalMinor);
        Assert.Equal(250, june.OnAccountMinor);
        Assert.Equal(-250, june.NetOutstandingMinor);
    }

    [Fact]
    public void ReversalMirroring_RestoresBillOpenBalanceAndReversesNewRef()
    {
        var b1 = Guid.NewGuid();
        var bills = new[] { new BillInfo(b1, Acc, "INV-1", new(2026, 4, 1), new(2026, 4, 30), -1000) };

        var allocs = new List<BillAllocationEntry>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 1), BillAllocationType.NewRef, -1000, b1),
            new(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 10), BillAllocationType.AgainstRef, 1000, b1),
            // Mirrored reversal of the settlement voucher
            new(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 12), BillAllocationType.AgainstRef, -1000, b1)
        };

        var afterSettlementReversal = BillOutstandingCalculator.CalculateForAccount(new(2026, 4, 15), Acc, bills, allocs);
        Assert.Single(afterSettlementReversal.Bills);
        Assert.Equal(-1000, afterSettlementReversal.OpenBillsTotalMinor);

        // Mirrored reversal of the original NewRef invoice
        allocs.Add(new(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 20), BillAllocationType.NewRef, 1000, b1));
        var afterInvoiceReversal = BillOutstandingCalculator.CalculateForAccount(new(2026, 4, 30), Acc, bills, allocs);
        Assert.Empty(afterInvoiceReversal.Bills);
        Assert.Equal(0, afterInvoiceReversal.NetOutstandingMinor);
    }

    [Fact]
    public void DefensiveErrors_RejectInvalidAllocationsAndDuplicateBillIds()
    {
        var b1 = Guid.NewGuid();
        var bills = new[] { new BillInfo(b1, Acc, "INV-1", new(2026, 4, 1), null, -100) };

        Assert.Throws<InvalidOperationException>(() =>
            BillOutstandingCalculator.CalculateForAccount(
                new(2026, 4, 1),
                Acc,
                [bills[0], bills[0]],
                []));

        Assert.Throws<InvalidOperationException>(() =>
            BillOutstandingCalculator.CalculateForAccount(
                new(2026, 4, 1),
                Acc,
                bills,
                [new(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 1), BillAllocationType.OnAccount, 50, b1)]));

        Assert.Throws<InvalidOperationException>(() =>
            BillOutstandingCalculator.CalculateForAccount(
                new(2026, 4, 1),
                Acc,
                bills,
                [new(Guid.NewGuid(), Guid.NewGuid(), Acc, new(2026, 4, 1), BillAllocationType.AgainstRef, 50, Guid.NewGuid())]));
    }
}
