using TheBook.Core.CostCentres;

namespace TheBook.Core.Tests;

public sealed class VoucherValidatorCostCentreTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static readonly Guid CashId = Id(1);
    private static readonly Guid RentId = Id(2);
    private static readonly Guid LeafNorth = Id(10);
    private static readonly Guid LeafSouth = Id(11);
    private static readonly Guid GroupId = Id(12);
    private static readonly Guid InactiveId = Id(13);
    private static readonly Guid UnknownId = Id(99);

    private static readonly BookFeatures Enabled =
        BookFeatures.Default with { CostCentresEnabled = true };

    private static IReadOnlyDictionary<Guid, Account> Accounts() => new[]
    {
        new Account(CashId, null, "1000", "Cash", AccountType.Asset, false, true, null),
        new Account(RentId, null, "5000", "Rent", AccountType.Expense, false, true, null),
    }.ToDictionary(a => a.Id);

    private static IReadOnlyDictionary<Guid, CostCentreRef> CostCentres() => new[]
    {
        new CostCentreRef(LeafNorth, true, false, "North"),
        new CostCentreRef(LeafSouth, true, false, "South"),
        new CostCentreRef(GroupId, true, true, "Regions"),
        new CostCentreRef(InactiveId, false, false, "Legacy"),
    }.ToDictionary(c => c.Id);

    private static BookSettings Settings() =>
        new("Test Book", "USD", 2, 4, new DateOnly(2026, 4, 1));

    private static VoucherDraft Draft(params VoucherLineDraft[] lines) =>
        new(VoucherType.Journal, new DateOnly(2026, 4, 1), null, null, lines);

    private static VoucherLineDraft AllocatedLine(
        Guid accountId,
        long amount,
        params CostCentreAllocationInput[] allocations) =>
        new(accountId, amount, null, CostAllocations: allocations);

    [Fact]
    public void Valid_allocations_pass_when_feature_enabled_and_refs_provided()
    {
        var draft = Draft(
            AllocatedLine(
                RentId,
                -1000,
                new CostCentreAllocationInput(LeafNorth, -600),
                new CostCentreAllocationInput(LeafSouth, -400)),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, costCentres: CostCentres());

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Allocations_are_rejected_when_feature_is_disabled()
    {
        var draft = Draft(
            AllocatedLine(RentId, -1000, new CostCentreAllocationInput(LeafNorth, -1000)),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: BookFeatures.Default, costCentres: CostCentres());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("disabled", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, e => e.Contains("Line 1", StringComparison.Ordinal));
    }

    [Fact]
    public void Allocations_require_cost_centre_reference_map()
    {
        var draft = Draft(
            AllocatedLine(RentId, -1000, new CostCentreAllocationInput(LeafNorth, -1000)),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, costCentres: null);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("reference data", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Invalid_allocations_are_reported_with_line_prefix()
    {
        var draft = Draft(
            AllocatedLine(
                RentId,
                -1000,
                new CostCentreAllocationInput(LeafNorth, -500),
                new CostCentreAllocationInput(GroupId, -400)),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, costCentres: CostCentres());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.StartsWith("Line 1: ", StringComparison.Ordinal)
            && e.Contains("group", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, e =>
            e.Contains("does not equal the line amount", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Allocation_validator_errors_are_surfaced(int scenario)
    {
        var allocations = scenario switch
        {
            2 => new[] { new CostCentreAllocationInput(UnknownId, -1000) },
            3 => new[] { new CostCentreAllocationInput(InactiveId, -1000) },
            4 => new[] { new CostCentreAllocationInput(LeafNorth, 1000) },
            _ => new[]
            {
                new CostCentreAllocationInput(LeafNorth, -500),
                new CostCentreAllocationInput(LeafNorth, -500),
            },
        };
        var draft = Draft(
            AllocatedLine(RentId, -1000, allocations),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, costCentres: CostCentres());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.StartsWith("Line 1: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Empty_allocation_list_is_treated_as_unallocated()
    {
        var draft = Draft(
            new VoucherLineDraft(RentId, -1000, null, CostAllocations: []),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Lines_without_allocations_are_unaffected_by_disabled_feature()
    {
        var draft = Draft(
            new VoucherLineDraft(RentId, -1000, null),
            new VoucherLineDraft(CashId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: BookFeatures.Default);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }
}
