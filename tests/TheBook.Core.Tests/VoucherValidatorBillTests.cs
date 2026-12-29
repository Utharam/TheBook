using TheBook.Core.Bills;

namespace TheBook.Core.Tests;

public sealed class VoucherValidatorBillTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static readonly Guid CashId = Id(1);
    private static readonly Guid SalesId = Id(2);
    private static readonly Guid CustomerId = Id(3);
    private static readonly Guid SupplierId = Id(4);
    private static readonly Guid UnknownId = Id(99);

    private static readonly Guid BillId = Id(100);
    private static readonly Guid OtherBillId = Id(101);
    private static readonly Guid SettledBillId = Id(102);
    private static readonly Guid OtherAccountBillId = Id(103);

    private static readonly BookFeatures Enabled =
        BookFeatures.Default with { BillByBillEnabled = true };

    private static BookSettings Settings() =>
        new("Test Book", "USD", 2, 4, new DateOnly(2026, 4, 1));

    private static IReadOnlyDictionary<Guid, Account> Accounts() => new[]
    {
        new Account(CashId, null, "1000", "Cash", AccountType.Asset, false, true, null),
        new Account(SalesId, null, "4000", "Sales", AccountType.Revenue, false, true, null),
        new Account(CustomerId, null, "1200", "Customers", AccountType.Asset, false, true, null,
            IsBillWise: true),
        new Account(SupplierId, null, "2100", "Suppliers", AccountType.Liability, false, true, null,
            IsBillWise: true),
    }.ToDictionary(a => a.Id);

    private static IReadOnlyDictionary<Guid, BillRef> BillRefs() => new[]
    {
        new BillRef(BillId, CustomerId, "INV-1", -1000),
        new BillRef(OtherBillId, CustomerId, "INV-2", 500),
        new BillRef(SettledBillId, CustomerId, "INV-3", 0),
        new BillRef(OtherAccountBillId, SupplierId, "BILL-1", 800),
    }.ToDictionary(b => b.Id);

    private static VoucherDraft Draft(params VoucherLineDraft[] lines) =>
        new(VoucherType.Journal, new DateOnly(2026, 4, 2), null, null, lines);

    private static VoucherLineDraft BillLine(
        Guid accountId,
        long amount,
        params BillAllocationInput[] allocations) =>
        new(accountId, amount, null, BillAllocations: allocations);

    [Fact]
    public void Valid_new_ref_passes_when_feature_enabled_and_refs_provided()
    {
        var draft = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.NewRef, -1000,
                NewBillNumber: "INV-9",
                NewBillDate: new DateOnly(2026, 4, 2),
                NewDueDate: new DateOnly(2026, 5, 2))),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Valid_against_ref_on_account_and_split_allocations_pass()
    {
        var draft = Draft(
            BillLine(
                CustomerId,
                1500,
                new BillAllocationInput(BillAllocationType.AgainstRef, 1000, BillId: BillId),
                new BillAllocationInput(BillAllocationType.OnAccount, 500)),
            new VoucherLineDraft(CashId, -1500, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Supplier_against_ref_passes()
    {
        var draft = Draft(
            BillLine(SupplierId, -800, new BillAllocationInput(
                BillAllocationType.AgainstRef, -800, BillId: OtherAccountBillId)),
            new VoucherLineDraft(CashId, 800, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Allocations_are_rejected_when_feature_is_disabled()
    {
        var draft = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(BillAllocationType.OnAccount, -1000)),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: BookFeatures.Default, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.StartsWith("Line 1", StringComparison.Ordinal)
            && e.Contains("disabled", StringComparison.OrdinalIgnoreCase)
            && e.Contains("Bill-by-Bill", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Bill_wise_account_requires_allocations_when_feature_enabled()
    {
        var nullAllocations = Draft(
            new VoucherLineDraft(CustomerId, -1000, null),
            new VoucherLineDraft(SalesId, 1000, null));
        var emptyAllocations = Draft(
            new VoucherLineDraft(CustomerId, -1000, null, BillAllocations: []),
            new VoucherLineDraft(SalesId, 1000, null));

        var first = VoucherValidator.Validate(
            nullAllocations, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());
        var second = VoucherValidator.Validate(
            emptyAllocations, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(first.IsValid);
        Assert.Contains(first.Errors, e =>
            e.Contains("bill-wise", StringComparison.OrdinalIgnoreCase)
            && e.Contains("requires bill allocations", StringComparison.OrdinalIgnoreCase));
        Assert.False(second.IsValid);
        Assert.Contains(second.Errors, e =>
            e.Contains("requires bill allocations", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Bill_wise_account_without_allocations_is_allowed_when_feature_disabled()
    {
        var draft = Draft(
            new VoucherLineDraft(CustomerId, -1000, null),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: BookFeatures.Default);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Non_bill_wise_account_rejects_bill_allocations()
    {
        var draft = Draft(
            BillLine(SalesId, 1000, new BillAllocationInput(BillAllocationType.OnAccount, 1000)),
            new VoucherLineDraft(CashId, -1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("not bill-wise", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Allocations_require_bill_reference_map()
    {
        var draft = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.NewRef, -1000,
                NewBillNumber: "INV-9", NewBillDate: new DateOnly(2026, 4, 2))),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: null);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("bill reference data", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Sum_mismatch_and_wrong_sign_are_reported_with_line_prefix()
    {
        var draft = Draft(
            BillLine(
                CustomerId,
                -1000,
                new BillAllocationInput(
                    BillAllocationType.NewRef, -600,
                    NewBillNumber: "INV-9", NewBillDate: new DateOnly(2026, 4, 2)),
                new BillAllocationInput(BillAllocationType.OnAccount, -300)),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.StartsWith("Line 1: ", StringComparison.Ordinal)
            && e.Contains("does not equal the line amount", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Against_ref_unknown_bill_is_rejected()
    {
        var draft = Draft(
            BillLine(CustomerId, 1000, new BillAllocationInput(
                BillAllocationType.AgainstRef, 1000, BillId: Guid.NewGuid())),
            new VoucherLineDraft(CashId, -1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("unknown bill", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Against_ref_on_other_account_bill_is_rejected()
    {
        var draft = Draft(
            BillLine(CustomerId, 800, new BillAllocationInput(
                BillAllocationType.AgainstRef, 800, BillId: OtherAccountBillId)),
            new VoucherLineDraft(CashId, -800, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("different account", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Against_ref_over_settlement_names_remaining_open_amount()
    {
        var draft = Draft(
            BillLine(CustomerId, 1200, new BillAllocationInput(
                BillAllocationType.AgainstRef, 1200, BillId: BillId)),
            new VoucherLineDraft(CashId, -1200, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("exceeds remaining open balance", StringComparison.OrdinalIgnoreCase)
            && e.Contains("remaining open: 1000 Dr", StringComparison.Ordinal));
    }

    [Fact]
    public void Against_ref_wrong_sign_and_settled_bill_are_rejected()
    {
        var wrongSign = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.AgainstRef, -1000, BillId: BillId)),
            new VoucherLineDraft(CashId, 1000, null));
        var settled = Draft(
            BillLine(CustomerId, 100, new BillAllocationInput(
                BillAllocationType.AgainstRef, 100, BillId: SettledBillId)),
            new VoucherLineDraft(CashId, -100, null));

        var wrongSignResult = VoucherValidator.Validate(
            wrongSign, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());
        var settledResult = VoucherValidator.Validate(
            settled, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(wrongSignResult.IsValid);
        Assert.Contains(wrongSignResult.Errors, e =>
            e.Contains("opposite sign", StringComparison.OrdinalIgnoreCase));
        Assert.False(settledResult.IsValid);
        Assert.Contains(settledResult.Errors, e =>
            e.Contains("already fully settled", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void On_account_with_bill_id_or_bill_number_is_rejected()
    {
        var withBill = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.OnAccount, -1000, BillId: BillId)),
            new VoucherLineDraft(SalesId, 1000, null));
        var withNumber = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.OnAccount, -1000, NewBillNumber: "ADV-1")),
            new VoucherLineDraft(SalesId, 1000, null));

        var first = VoucherValidator.Validate(
            withBill, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());
        var second = VoucherValidator.Validate(
            withNumber, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(first.IsValid);
        Assert.Contains(first.Errors, e => e.Contains("null bill id", StringComparison.OrdinalIgnoreCase));
        Assert.False(second.IsValid);
        Assert.Contains(second.Errors, e => e.Contains("bill number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void New_ref_requires_number_and_date_and_unique_number()
    {
        var missing = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.NewRef, -1000)),
            new VoucherLineDraft(SalesId, 1000, null));
        var duplicateExisting = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.NewRef, -1000,
                NewBillNumber: "inv-1", NewBillDate: new DateOnly(2026, 4, 2))),
            new VoucherLineDraft(SalesId, 1000, null));
        var dueBeforeBill = Draft(
            BillLine(CustomerId, -1000, new BillAllocationInput(
                BillAllocationType.NewRef, -1000,
                NewBillNumber: "INV-9",
                NewBillDate: new DateOnly(2026, 4, 10),
                NewDueDate: new DateOnly(2026, 4, 9))),
            new VoucherLineDraft(SalesId, 1000, null));

        var missingResult = VoucherValidator.Validate(
            missing, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());
        var duplicateResult = VoucherValidator.Validate(
            duplicateExisting, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());
        var dueResult = VoucherValidator.Validate(
            dueBeforeBill, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(missingResult.IsValid);
        Assert.Contains(missingResult.Errors, e => e.Contains("bill number", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(missingResult.Errors, e => e.Contains("bill date", StringComparison.OrdinalIgnoreCase));
        Assert.False(duplicateResult.IsValid);
        Assert.Contains(duplicateResult.Errors, e => e.Contains("already exists", StringComparison.OrdinalIgnoreCase));
        Assert.False(dueResult.IsValid);
        Assert.Contains(dueResult.Errors, e => e.Contains("due date", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Duplicate_new_ref_within_one_line_is_rejected()
    {
        var draft = Draft(
            BillLine(
                CustomerId,
                -1000,
                new BillAllocationInput(
                    BillAllocationType.NewRef, -500,
                    NewBillNumber: "INV-9", NewBillDate: new DateOnly(2026, 4, 2)),
                new BillAllocationInput(
                    BillAllocationType.NewRef, -500,
                    NewBillNumber: "inv-9", NewBillDate: new DateOnly(2026, 4, 2))),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("duplicates bill number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Unknown_account_with_allocations_reports_unknown_account()
    {
        var draft = Draft(
            BillLine(UnknownId, -1000, new BillAllocationInput(
                BillAllocationType.NewRef, -1000,
                NewBillNumber: "INV-9", NewBillDate: new DateOnly(2026, 4, 2))),
            new VoucherLineDraft(SalesId, 1000, null));

        var result = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: Enabled, billRefs: BillRefs());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e =>
            e.Contains("unknown account", StringComparison.OrdinalIgnoreCase));
    }
}
