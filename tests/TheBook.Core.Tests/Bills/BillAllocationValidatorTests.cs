using TheBook.Core.Bills;

namespace TheBook.Core.Tests.Bills;

public sealed class BillAllocationValidatorTests
{
    private static readonly Guid CustomerA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid CustomerB = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid Inv1 = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid InvSettled = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid Adv1 = Guid.Parse("10000000-0000-0000-0000-000000000003");
    private static readonly Guid OtherInv = Guid.Parse("10000000-0000-0000-0000-000000000004");
    private static readonly DateOnly BillDate = new(2026, 4, 1);

    private static IReadOnlyDictionary<Guid, BillRef> Existing => new Dictionary<Guid, BillRef>
    {
        [Inv1] = new(Inv1, CustomerA, "INV-001", OpenBalanceMinor: -1000),
        [InvSettled] = new(InvSettled, CustomerA, "INV-000", OpenBalanceMinor: 0),
        [Adv1] = new(Adv1, CustomerA, "ADV-001", OpenBalanceMinor: 300),
        [OtherInv] = new(OtherInv, CustomerB, "INV-900", OpenBalanceMinor: -500)
    };

    [Fact]
    public void EmptyAllocations_AreValid()
    {
        var result = BillAllocationValidator.Validate(CustomerA, -1000, [], Existing);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void ValidNewRef_AgainstRef_AndOnAccount_Pass()
    {
        var newRef = BillAllocationValidator.Validate(
            CustomerA,
            -1000,
            [new(BillAllocationType.NewRef, -1000, NewBillNumber: "INV-002", NewBillDate: BillDate, NewDueDate: BillDate.AddDays(30))],
            Existing);
        Assert.True(newRef.IsValid);

        // Receipt settling Inv1 partially + OnAccount remainder.
        var againstAndOnAcc = BillAllocationValidator.Validate(
            CustomerA,
            1000,
            [
                new(BillAllocationType.AgainstRef, 700, BillId: Inv1),
                new(BillAllocationType.OnAccount, 300)
            ],
            Existing);
        Assert.True(againstAndOnAcc.IsValid);

        // Adjusting a credit advance (Adv1 = +300) with a debit line (-300).
        var settleAdvance = BillAllocationValidator.Validate(
            CustomerA,
            -300,
            [new(BillAllocationType.AgainstRef, -300, BillId: Adv1)],
            Existing);
        Assert.True(settleAdvance.IsValid);
    }

    [Fact]
    public void NewRef_RequiresNumberAndDate_AndChecksDueDate()
    {
        var result = BillAllocationValidator.Validate(
            CustomerA,
            -1000,
            [
                new(BillAllocationType.NewRef, -500, BillId: Guid.Empty, NewBillNumber: "  ", NewBillDate: null),
                new(BillAllocationType.NewRef, -500, NewBillNumber: "INV-003", NewBillDate: BillDate, NewDueDate: BillDate.AddDays(-1))
            ],
            Existing);

        Assert.False(result.IsValid);
        Assert.Equal(4, result.Errors.Count);
        Assert.Contains("empty bill id", result.Errors[0]);
        Assert.Contains("requires a bill number", result.Errors[1]);
        Assert.Contains("requires a bill date", result.Errors[2]);
        Assert.Contains("cannot be earlier than bill date", result.Errors[3]);
    }

    [Fact]
    public void NewRef_EnforcesCaseInsensitiveUniquenessWithinAccountOnly()
    {
        var dupExisting = BillAllocationValidator.Validate(
            CustomerA,
            -500,
            [new(BillAllocationType.NewRef, -500, NewBillNumber: "inv-001", NewBillDate: BillDate)],
            Existing);
        Assert.False(dupExisting.IsValid);
        Assert.Contains("already exists for this account", dupExisting.Errors[0]);

        var dupClosedSet = BillAllocationValidator.Validate(
            CustomerA,
            -500,
            [new(BillAllocationType.NewRef, -500, NewBillNumber: "old-777", NewBillDate: BillDate)],
            Existing,
            new HashSet<string> { "OLD-777" });
        Assert.False(dupClosedSet.IsValid);
        Assert.Contains("already exists for this account", dupClosedSet.Errors[0]);

        var dupSameLine = BillAllocationValidator.Validate(
            CustomerA,
            -1000,
            [
                new(BillAllocationType.NewRef, -500, NewBillNumber: "INV-010", NewBillDate: BillDate),
                new(BillAllocationType.NewRef, -500, NewBillNumber: "inv-010", NewBillDate: BillDate)
            ],
            Existing);
        Assert.False(dupSameLine.IsValid);
        Assert.Contains("duplicates bill number", dupSameLine.Errors[0]);

        // INV-900 exists on CustomerB, so CustomerA may still use it.
        var otherAccountNumber = BillAllocationValidator.Validate(
            CustomerA,
            -500,
            [new(BillAllocationType.NewRef, -500, NewBillNumber: "INV-900", NewBillDate: BillDate)],
            Existing);
        Assert.True(otherAccountNumber.IsValid);
    }

    [Fact]
    public void OnAccount_RejectsBillIdAndBillNumber()
    {
        var result = BillAllocationValidator.Validate(
            CustomerA,
            500,
            [new(BillAllocationType.OnAccount, 500, BillId: Inv1, NewBillNumber: "X")],
            Existing);

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Errors.Count);
        Assert.Contains("null bill id", result.Errors[0]);
        Assert.Contains("must not specify a bill number", result.Errors[1]);
    }

    [Fact]
    public void AgainstRef_RejectsMissingUnknownWrongAccountAndSettled()
    {
        var result = BillAllocationValidator.Validate(
            CustomerA,
            400,
            [
                new(BillAllocationType.AgainstRef, 100, BillId: null),
                new(BillAllocationType.AgainstRef, 100, BillId: Guid.NewGuid()),
                new(BillAllocationType.AgainstRef, 100, BillId: OtherInv),
                new(BillAllocationType.AgainstRef, 100, BillId: InvSettled)
            ],
            Existing);

        Assert.False(result.IsValid);
        Assert.Equal(4, result.Errors.Count);
        Assert.Contains("valid bill id", result.Errors[0]);
        Assert.Contains("unknown bill", result.Errors[1]);
        Assert.Contains("different account", result.Errors[2]);
        Assert.Contains("already fully settled", result.Errors[3]);
    }

    [Fact]
    public void AgainstRef_RejectsSameSignAsBill_AndOverSettlementNamingRemainingOpen()
    {
        var sameSignAsBill = BillAllocationValidator.Validate(
            CustomerA,
            -200,
            [new(BillAllocationType.AgainstRef, -200, BillId: Inv1)],
            Existing);
        Assert.False(sameSignAsBill.IsValid);
        Assert.Contains("opposite sign", sameSignAsBill.Errors[0]);
        Assert.Contains("1000 Dr", sameSignAsBill.Errors[0]);

        var overSettle = BillAllocationValidator.Validate(
            CustomerA,
            1200,
            [new(BillAllocationType.AgainstRef, 1200, BillId: Inv1)],
            Existing);
        Assert.False(overSettle.IsValid);
        Assert.Contains("exceeds remaining open balance", overSettle.Errors[0]);
        Assert.Contains("1000 Dr", overSettle.Errors[0]);
        Assert.Contains("1200", overSettle.Errors[0]);
    }

    [Fact]
    public void AgainstRef_MultipleSplitsOnSameBill_TrackRunningRemainingBalance()
    {
        var result = BillAllocationValidator.Validate(
            CustomerA,
            1200,
            [
                new(BillAllocationType.AgainstRef, 600, BillId: Inv1),
                new(BillAllocationType.AgainstRef, 600, BillId: Inv1)
            ],
            Existing);

        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
        Assert.Contains("Allocation 2", result.Errors[0]);
        Assert.Contains("400 Dr", result.Errors[0]);
    }

    [Fact]
    public void SumMismatch_ZeroLine_AndInt128Overflow_AreHandledSafely()
    {
        var zeroLine = BillAllocationValidator.Validate(
            CustomerA,
            0,
            [new(BillAllocationType.OnAccount, 100)],
            Existing);
        Assert.False(zeroLine.IsValid);
        Assert.Contains("zero-amount line", zeroLine.Errors[0]);

        var extreme = BillAllocationValidator.Validate(
            CustomerA,
            long.MinValue,
            [
                new(BillAllocationType.OnAccount, long.MinValue),
                new(BillAllocationType.OnAccount, long.MinValue)
            ],
            Existing);
        Assert.False(extreme.IsValid);
        Assert.Contains(((Int128)long.MinValue + long.MinValue).ToString(), extreme.Errors[0]);
    }
}
