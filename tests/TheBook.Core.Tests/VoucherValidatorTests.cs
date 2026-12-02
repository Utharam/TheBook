using TheBook.Core;

namespace TheBook.Core.Tests;

public class VoucherValidatorTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static readonly Guid CashId = Id(1);
    private static readonly Guid SalesId = Id(2);
    private static readonly Guid GroupId = Id(3);
    private static readonly Guid InactiveId = Id(4);
    private static readonly Guid UnknownId = Id(99);

    private static IReadOnlyDictionary<Guid, Account> Accounts() => new[]
    {
        new Account(CashId, null, "1000", "Cash", AccountType.Asset, false, true, null),
        new Account(SalesId, null, "4000", "Sales", AccountType.Revenue, false, true, null),
        new Account(GroupId, null, "1100", "Current Assets", AccountType.Asset, true, true, null),
        new Account(InactiveId, null, "1050", "Closed Bank", AccountType.Asset, false, false, null),
    }.ToDictionary(a => a.Id);

    private static BookSettings Settings() => new("Test Book", "USD", 2, 4, new DateOnly(2026, 4, 1));

    private static VoucherDraft Draft(long first, long second, Guid? firstAccount = null, DateOnly? date = null)
        => new(VoucherType.Journal, date ?? new DateOnly(2026, 4, 1), null, null,
            new[]
            {
                new VoucherLineDraft(firstAccount ?? CashId, first, null),
                new VoucherLineDraft(SalesId, second, null)
            });

    [Fact]
    public void Validator_requires_at_least_two_lines()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 4, 1), null, null,
            new[] { new VoucherLineDraft(CashId, -100, null) });

        Assert.False(VoucherValidator.Validate(draft, Accounts(), Settings()).IsValid);
    }

    [Fact]
    public void Validator_rejects_unbalanced_entry()
    {
        var result = VoucherValidator.Validate(Draft(-100, 90), Accounts(), Settings());

        Assert.Contains("zero", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_rejects_group_and_inactive_accounts()
    {
        var group = VoucherValidator.Validate(Draft(-100, 100, GroupId), Accounts(), Settings());
        var inactive = VoucherValidator.Validate(Draft(-100, 100, InactiveId), Accounts(), Settings());

        Assert.False(group.IsValid);
        Assert.Contains("group", string.Join(" ", group.Errors), StringComparison.OrdinalIgnoreCase);
        Assert.False(inactive.IsValid);
        Assert.Contains("inactive", string.Join(" ", inactive.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_rejects_unknown_account()
    {
        var result = VoucherValidator.Validate(Draft(-100, 100, UnknownId), Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("unknown", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_rejects_zero_amount_line()
    {
        var result = VoucherValidator.Validate(Draft(0, 0), Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("zero", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_rejects_non_opening_before_books_start()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 3, 31), null, null,
            new[] { new VoucherLineDraft(CashId, -100, null), new VoucherLineDraft(SalesId, 100, null) });

        Assert.False(VoucherValidator.Validate(draft, Accounts(), Settings()).IsValid);
    }

    [Fact]
    public void Validator_accepts_opening_on_day_before_books_start()
    {
        var draft = new VoucherDraft(VoucherType.Opening, new DateOnly(2026, 3, 31), null, null,
            new[] { new VoucherLineDraft(CashId, -100, null), new VoucherLineDraft(SalesId, 100, null) });
        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), isOpening: true);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Validator_rejects_opening_on_books_start_date()
    {
        var draft = new VoucherDraft(VoucherType.Opening, new DateOnly(2026, 4, 1), null, null,
            new[] { new VoucherLineDraft(CashId, -100, null), new VoucherLineDraft(SalesId, 100, null) });
        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("opening", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_rejects_opening_flag_on_journal_type()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 3, 31), null, null,
            new[] { new VoucherLineDraft(CashId, -100, null), new VoucherLineDraft(SalesId, 100, null) });
        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), isOpening: true);

        Assert.False(result.IsValid);
        Assert.Contains("Opening", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_does_not_let_long_overflow_pass_zero_sum()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 4, 1), null, null,
            new[]
            {
                new VoucherLineDraft(CashId, long.MaxValue, null),
                new VoucherLineDraft(SalesId, long.MaxValue, null),
                new VoucherLineDraft(CashId, 2, null)
            });
        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("zero", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_accepts_balanced_entry()
        => Assert.True(VoucherValidator.Validate(Draft(-100, 100), Accounts(), Settings()).IsValid);

    [Fact]
    public void Validator_rejects_undefined_voucher_type()
    {
        var draft = new VoucherDraft((VoucherType)999, new DateOnly(2026, 4, 1), null, null,
            new[] { new VoucherLineDraft(CashId, -100, null), new VoucherLineDraft(SalesId, 100, null) });

        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("type", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_collects_multiple_errors()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 1, 1), null, null,
            new[] { new VoucherLineDraft(UnknownId, 5, null) });

        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count >= 3, string.Join(" ", result.Errors));
    }
}
