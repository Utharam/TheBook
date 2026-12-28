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

        Assert.False(result.IsValid);
        Assert.Equal(
            ["Credits are short by 0.10 — add to a Credit line or reduce Debit."],
            result.Errors);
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
        Assert.Equal(
            ["Debits are short by 1,84,46,74,40,73,70,95,516.16 — add to a Debit line or reduce Credit."],
            result.Errors);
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

    [Theory]
    [InlineData(-200000, 100000, "Credits are short by 1,000.00 — add to a Credit line or reduce Debit.")]
    [InlineData(-100000, 200000, "Debits are short by 1,000.00 — add to a Debit line or reduce Credit.")]
    public void Variance_message_names_magnitude_short_side_and_action(long first, long second, string expected)
    {
        var result = VoucherValidator.Validate(Draft(first, second), Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Equal([expected], result.Errors);
    }

    [Theory]
    [InlineData(-125000000, 10000000, "Credits are short by 11,50,000.00 — add to a Credit line or reduce Debit.")]
    [InlineData(-10000000, 125000000, "Debits are short by 11,50,000.00 — add to a Debit line or reduce Credit.")]
    public void Variance_message_uses_indian_grouping_for_large_amounts(long first, long second, string expected)
    {
        var result = VoucherValidator.Validate(Draft(first, second), Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Equal([expected], result.Errors);
    }

    [Theory]
    [InlineData(-100, 99, "Credits are short by 0.01 — add to a Credit line or reduce Debit.")]
    [InlineData(-99, 100, "Debits are short by 0.01 — add to a Debit line or reduce Credit.")]
    public void Variance_message_preserves_minor_unit_precision(long first, long second, string expected)
    {
        var result = VoucherValidator.Validate(Draft(first, second), Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Equal([expected], result.Errors);
    }

    [Theory]
    [InlineData(0, "Credits are short by 100 — add to a Credit line or reduce Debit.")]
    [InlineData(3, "Credits are short by 0.100 — add to a Credit line or reduce Debit.")]
    public void Variance_message_respects_book_decimal_scale(int decimalPlaces, string expected)
    {
        var settings = Settings() with { DecimalPlaces = decimalPlaces };
        var result = VoucherValidator.Validate(Draft(-1000, 900), Accounts(), settings);

        Assert.False(result.IsValid);
        Assert.Equal([expected], result.Errors);
    }

    [Fact]
    public void Variance_message_is_reported_for_single_line_draft()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 4, 1), null, null,
            new[] { new VoucherLineDraft(CashId, -100000, null) });

        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("A voucher must have at least two lines.", result.Errors);
        Assert.Contains("Credits are short by 1,000.00 — add to a Credit line or reduce Debit.", result.Errors);
    }

    [Fact]
    public void Single_zero_line_reports_zero_amount_but_no_variance()
    {
        var draft = new VoucherDraft(VoucherType.Journal, new DateOnly(2026, 4, 1), null, null,
            new[] { new VoucherLineDraft(CashId, 0, null) });

        var result = VoucherValidator.Validate(draft, Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Contains("Line 1 has a zero amount.", result.Errors);
        Assert.DoesNotContain(result.Errors, e => e.Contains("short by", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Variance_message_is_reported_alongside_zero_line_error()
    {
        var result = VoucherValidator.Validate(Draft(0, 100), Accounts(), Settings());

        Assert.False(result.IsValid);
        Assert.Equal(
            [
                "Line 1 has a zero amount.",
                "Debits are short by 1.00 — add to a Debit line or reduce Credit."
            ],
            result.Errors);
    }
}
