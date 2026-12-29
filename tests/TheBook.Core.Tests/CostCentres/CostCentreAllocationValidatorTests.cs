using TheBook.Core.CostCentres;

namespace TheBook.Core.Tests.CostCentres;

public sealed class CostCentreAllocationValidatorTests
{
    private static readonly Guid Sales = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Ops = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Inactive = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Group = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private static readonly Guid Missing = Guid.Parse("00000000-0000-0000-0000-000000000099");

    private static IReadOnlyDictionary<Guid, CostCentreRef> Centres => new Dictionary<Guid, CostCentreRef>
    {
        [Sales] = new(Sales, IsActive: true, IsGroup: false, Name: "Sales"),
        [Ops] = new(Ops, IsActive: true, IsGroup: false, Name: "Operations"),
        [Inactive] = new(Inactive, IsActive: false, IsGroup: false, Name: "Old Branch"),
        [Group] = new(Group, IsActive: true, IsGroup: true, Name: "Departments")
    };

    [Fact]
    public void EmptyAllocations_AreValid_EvenForZeroLine()
    {
        Assert.True(CostCentreAllocationValidator.Validate(-1000, [], Centres).IsValid);
        Assert.True(CostCentreAllocationValidator.Validate(1000, [], Centres).IsValid);
        Assert.True(CostCentreAllocationValidator.Validate(0, [], Centres).IsValid);
    }

    [Fact]
    public void ValidSplits_DebitAndCredit_Pass()
    {
        var debitResult = CostCentreAllocationValidator.Validate(
            -1000,
            [new(Sales, -600), new(Ops, -400)],
            Centres);
        Assert.True(debitResult.IsValid);
        Assert.Empty(debitResult.Errors);

        var creditResult = CostCentreAllocationValidator.Validate(
            500,
            [new(Sales, 500)],
            Centres);
        Assert.True(creditResult.IsValid);
    }

    [Fact]
    public void SignMismatch_IsRejectedWithClearMessage()
    {
        var result = CostCentreAllocationValidator.Validate(
            -1000,
            [new(Sales, -1200), new(Ops, 200)],
            Centres);

        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
        Assert.Contains("Allocation 2", result.Errors[0]);
        Assert.Contains("Dr", result.Errors[0]);
        Assert.Contains("Cr", result.Errors[0]);
    }

    [Fact]
    public void DuplicateCostCentre_IsRejectedOncePerDuplicate()
    {
        var result = CostCentreAllocationValidator.Validate(
            -1000,
            [new(Sales, -300), new(Sales, -700)],
            Centres);

        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
        Assert.Contains("duplicates", result.Errors[0]);
        Assert.Contains("Sales", result.Errors[0]);
    }

    [Fact]
    public void DuplicateInactiveCentre_ReportsDuplicateWithoutRepeatingInactive()
    {
        var result = CostCentreAllocationValidator.Validate(
            -1000,
            [new(Inactive, -400), new(Inactive, -600)],
            Centres);

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Errors.Count);
        Assert.Contains("inactive", result.Errors[0]);
        Assert.Contains("duplicates", result.Errors[1]);
    }

    [Fact]
    public void MissingInactiveGroupAndEmptyId_AreRejected()
    {
        var result = CostCentreAllocationValidator.Validate(
            -400,
            [
                new(Guid.Empty, -100),
                new(Missing, -100),
                new(Inactive, -100),
                new(Group, -100)
            ],
            Centres);

        Assert.False(result.IsValid);
        Assert.Equal(4, result.Errors.Count);
        Assert.Contains("empty cost centre id", result.Errors[0]);
        Assert.Contains("unknown cost centre", result.Errors[1]);
        Assert.Contains("inactive cost centre 'Old Branch'", result.Errors[2]);
        Assert.Contains("group cost centre 'Departments'", result.Errors[3]);
    }

    [Fact]
    public void ZeroAllocation_AndZeroLineWithAllocations_AreRejected()
    {
        var zeroAlloc = CostCentreAllocationValidator.Validate(
            -100,
            [new(Sales, -100), new(Ops, 0)],
            Centres);
        Assert.False(zeroAlloc.IsValid);
        Assert.Contains("Allocation 2 has a zero amount.", zeroAlloc.Errors);

        var zeroLine = CostCentreAllocationValidator.Validate(
            0,
            [new(Sales, -100)],
            Centres);
        Assert.False(zeroLine.IsValid);
        Assert.Contains("zero-amount line", zeroLine.Errors[0]);
    }

    [Fact]
    public void SumMismatch_ReportsExpectedAllocatedAndDifference()
    {
        var result = CostCentreAllocationValidator.Validate(
            -1000,
            [new(Sales, -600)],
            Centres);

        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
        Assert.Contains("-600", result.Errors[0]);
        Assert.Contains("-1000", result.Errors[0]);
        Assert.Contains("-400", result.Errors[0]);
    }

    [Fact]
    public void Int128Sum_HandlesExtremeValuesWithoutOverflow()
    {
        // Two long.MaxValue allocations on a long.MaxValue line must not throw OverflowException.
        var overflowSum = CostCentreAllocationValidator.Validate(
            long.MaxValue,
            [new(Sales, long.MaxValue), new(Ops, long.MaxValue)],
            Centres);

        Assert.False(overflowSum.IsValid);
        var expectedSum = (Int128)long.MaxValue + long.MaxValue;
        Assert.Contains(expectedSum.ToString(), overflowSum.Errors[0]);

        // long.MinValue must not throw from Math.Sign(long.MinValue).
        var minLine = CostCentreAllocationValidator.Validate(
            long.MinValue,
            [new(Sales, long.MinValue)],
            Centres);
        Assert.True(minLine.IsValid);

        // Two long.MinValue splits must report exact Int128 sum without throwing.
        var minOverflow = CostCentreAllocationValidator.Validate(
            long.MinValue,
            [new(Sales, long.MinValue), new(Ops, long.MinValue)],
            Centres);
        Assert.False(minOverflow.IsValid);
        Assert.Contains(((Int128)long.MinValue + long.MinValue).ToString(), minOverflow.Errors[0]);
    }

    [Fact]
    public void ThreeArgCostCentreRef_WorksWithoutOptionalName()
    {
        var id = Guid.NewGuid();
        var dict = new Dictionary<Guid, CostCentreRef>
        {
            [id] = new(id, IsActive: false, IsGroup: false)
        };

        var result = CostCentreAllocationValidator.Validate(-100, [new(id, -100)], dict);
        Assert.False(result.IsValid);
        Assert.Contains(id.ToString(), result.Errors[0]);
    }
}
