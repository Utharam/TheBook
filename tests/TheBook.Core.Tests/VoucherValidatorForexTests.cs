namespace TheBook.Core.Tests;

public sealed class VoucherValidatorForexTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static readonly Guid CashId = Id(1);
    private static readonly Guid SalesId = Id(2);

    private static IReadOnlyDictionary<Guid, Account> Accounts() => new[]
    {
        new Account(CashId, null, "1000", "Cash", AccountType.Asset, false, true, null),
        new Account(SalesId, null, "4000", "Sales", AccountType.Revenue, false, true, null),
    }.ToDictionary(a => a.Id);

    private static BookSettings Settings() =>
        new("Test Book", "USD", 2, 4, new DateOnly(2026, 4, 1));

    private static readonly BookFeatures FxEnabled = BookFeatures.Default with { FxEnabled = true };

    private static VoucherDraft Draft(params VoucherLineDraft[] lines) =>
        new(VoucherType.Journal, new DateOnly(2026, 4, 1), null, null, lines);

    private static VoucherLineDraft BaseLine(Guid accountId, long amount, string? currencyCode = null) =>
        new(accountId, amount, null, currencyCode);

    private static VoucherLineDraft ForeignLine(
        Guid accountId,
        long baseAmount,
        string? currencyCode = "EUR",
        string? fxRate = "1.10",
        long? fxAmountMinor = -100000,
        int? fxScale = 2) =>
        new(accountId, baseAmount, null, currencyCode, fxRate, fxAmountMinor, fxScale);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("USD")]
    [InlineData("usd")]
    public void Base_currency_line_accepts_no_fx_metadata(string? currencyCode)
    {
        var draft = Draft(
            BaseLine(CashId, -110000, currencyCode),
            BaseLine(SalesId, 110000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Theory]
    [InlineData("1.10", null, null)]
    [InlineData(null, -100000L, null)]
    [InlineData(null, null, 2)]
    public void Base_currency_line_rejects_fx_metadata(
        string? fxRate, long? fxAmountMinor, int? fxScale)
    {
        var draft = Draft(
            new VoucherLineDraft(CashId, -100000, null, "USD", fxRate, fxAmountMinor, fxScale),
            BaseLine(SalesId, 100000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("base currency", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Foreign_line_is_rejected_when_forex_is_disabled()
    {
        var draft = Draft(
            ForeignLine(CashId, -110000),
            BaseLine(SalesId, 110000));

        var withNullFeatures = VoucherValidator.Validate(draft, Accounts(), Settings());
        var withDefaults = VoucherValidator.Validate(
            draft, Accounts(), Settings(), features: BookFeatures.Default);

        Assert.False(withNullFeatures.IsValid);
        Assert.False(withDefaults.IsValid);
        Assert.Contains(withNullFeatures.Errors, error =>
            error.Contains("Forex is disabled", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Foreign_line_is_accepted_when_forex_is_enabled()
    {
        var draft = Draft(
            ForeignLine(CashId, -110000),
            BaseLine(SalesId, 110000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Theory]
    [InlineData("eur")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    [InlineData("ÉUR")]
    [InlineData("US$")]
    public void Foreign_currency_code_must_be_three_uppercase_ascii_letters(string code)
    {
        var draft = Draft(
            ForeignLine(CashId, -110000, currencyCode: code),
            BaseLine(SalesId, 110000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error =>
            error.Contains("three uppercase ASCII letters", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Foreign_line_requires_non_zero_fx_amount()
    {
        var missing = VoucherValidator.Validate(
            Draft(
                ForeignLine(CashId, -110000, fxAmountMinor: null),
                BaseLine(SalesId, 110000)),
            Accounts(),
            Settings(),
            features: FxEnabled);
        var zero = VoucherValidator.Validate(
            Draft(
                ForeignLine(CashId, -110000, fxAmountMinor: 0),
                BaseLine(SalesId, 110000)),
            Accounts(),
            Settings(),
            features: FxEnabled);

        Assert.False(missing.IsValid);
        Assert.Contains(missing.Errors, error => error.Contains("requires an FX amount", StringComparison.OrdinalIgnoreCase));
        Assert.False(zero.IsValid);
        Assert.Contains(zero.Errors, error => error.Contains("FX amount cannot be zero", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(-110000L, 100000L)]
    [InlineData(110000L, -100000L)]
    public void Foreign_line_fx_amount_must_have_same_sign_as_base_amount(
        long baseAmount, long fxAmountMinor)
    {
        var draft = Draft(
            ForeignLine(CashId, baseAmount, fxAmountMinor: fxAmountMinor),
            BaseLine(SalesId, -baseAmount));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error =>
            error.Contains("same sign", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Foreign_line_requires_fx_scale_between_zero_and_four()
    {
        var missing = VoucherValidator.Validate(
            Draft(
                ForeignLine(CashId, -110000, fxScale: null),
                BaseLine(SalesId, 110000)),
            Accounts(),
            Settings(),
            features: FxEnabled);
        var low = VoucherValidator.Validate(
            Draft(
                ForeignLine(CashId, -110000, fxScale: -1),
                BaseLine(SalesId, 110000)),
            Accounts(),
            Settings(),
            features: FxEnabled);
        var high = VoucherValidator.Validate(
            Draft(
                ForeignLine(CashId, -110000, fxScale: 5),
                BaseLine(SalesId, 110000)),
            Accounts(),
            Settings(),
            features: FxEnabled);

        Assert.False(missing.IsValid);
        Assert.Contains(missing.Errors, error => error.Contains("requires an FX scale", StringComparison.OrdinalIgnoreCase));
        Assert.False(low.IsValid);
        Assert.False(high.IsValid);
        Assert.Contains(high.Errors, error => error.Contains("between 0 and 4", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Foreign_line_accepts_fx_scale_boundaries(int scale)
    {
        var draft = Draft(
            ForeignLine(CashId, -110000, fxScale: scale),
            BaseLine(SalesId, 110000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1.2")]
    [InlineData("1,5")]
    public void Foreign_line_requires_positive_invariant_fx_rate(string? rate)
    {
        var draft = Draft(
            ForeignLine(CashId, -110000, fxRate: rate),
            BaseLine(SalesId, 110000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error =>
            error.Contains("FX rate", StringComparison.OrdinalIgnoreCase)
            && error.Contains("positive", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Foreign_line_allows_effective_rate_override_when_base_amounts_balance()
    {
        // 100.00 EUR at 83.5025 would convert to 8,350.25, but the bank statement
        // supplied 8,300.00. The posted base amount is preserved and validated only
        // against the base-currency zero-sum invariant.
        var draft = Draft(
            ForeignLine(CashId, -830000, currencyCode: "EUR", fxRate: "83.5025", fxAmountMinor: -10000, fxScale: 2),
            BaseLine(SalesId, 830000));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.True(result.IsValid, string.Join(" ", result.Errors));
    }

    [Fact]
    public void Foreign_lines_still_must_balance_in_base_currency()
    {
        var draft = Draft(
            ForeignLine(CashId, -110000),
            BaseLine(SalesId, 109999));

        var result = VoucherValidator.Validate(draft, Accounts(), Settings(), features: FxEnabled);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("short by", StringComparison.OrdinalIgnoreCase));
    }
}
