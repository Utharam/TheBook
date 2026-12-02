using TheBook.Core;

namespace TheBook.Core.Tests;

public class VoucherDraftFactoryTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static readonly Guid CashId = Id(1);
    private static readonly Guid SalesId = Id(2);

    [Fact]
    public void Voucher_draft_factory_maps_debit_negative_and_credit_positive()
    {
        Assert.Equal(-1234, VoucherDraftFactory.Line(CashId, DebitCredit.Debit, 1234).AmountMinor);
        Assert.Equal(1234, VoucherDraftFactory.Line(SalesId, DebitCredit.Credit, 1234).AmountMinor);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Voucher_draft_factory_rejects_non_positive_amount(long amount)
        => Assert.Throws<ArgumentOutOfRangeException>(
            () => VoucherDraftFactory.Line(CashId, DebitCredit.Debit, amount));

    [Fact]
    public void Voucher_draft_factory_preserves_account_and_memo()
    {
        var line = VoucherDraftFactory.Line(CashId, DebitCredit.Credit, 500, "memo");

        Assert.Equal(CashId, line.AccountId);
        Assert.Equal(500, line.AmountMinor);
        Assert.Equal("memo", line.Memo);
    }

    [Fact]
    public void Voucher_draft_factory_totals_sums_sides_separately()
    {
        var lines = new List<VoucherLineDraft>
        {
            VoucherDraftFactory.Line(CashId, DebitCredit.Debit, 150),
            VoucherDraftFactory.Line(SalesId, DebitCredit.Credit, 100),
            VoucherDraftFactory.Line(SalesId, DebitCredit.Credit, 50),
            VoucherDraftFactory.Line(CashId, DebitCredit.Debit, 25),
        };

        var totals = VoucherDraftFactory.Totals(lines);

        Assert.Equal(175, totals.DebitMinor);
        Assert.Equal(150, totals.CreditMinor);
    }

    [Fact]
    public void Voucher_draft_factory_totals_difference_is_debit_minus_credit()
    {
        var unbalanced = new List<VoucherLineDraft>
        {
            VoucherDraftFactory.Line(CashId, DebitCredit.Debit, 1000),
            VoucherDraftFactory.Line(SalesId, DebitCredit.Credit, 900),
        };

        var totals = VoucherDraftFactory.Totals(unbalanced);

        Assert.Equal(100, totals.DifferenceMinor);
        Assert.Equal(-100, VoucherDraftFactory.Totals(
            [VoucherDraftFactory.Line(CashId, DebitCredit.Credit, 100)]).DifferenceMinor);
    }

    [Fact]
    public void Voucher_draft_factory_totals_handles_empty_and_balanced()
    {
        Assert.Equal((0, 0),
            (VoucherDraftFactory.Totals([]).DebitMinor, VoucherDraftFactory.Totals([]).CreditMinor));

        var balanced = new List<VoucherLineDraft>
        {
            VoucherDraftFactory.Line(CashId, DebitCredit.Debit, 500),
            VoucherDraftFactory.Line(SalesId, DebitCredit.Credit, 500),
        };

        var totals = VoucherDraftFactory.Totals(balanced);
        Assert.Equal(0, totals.DifferenceMinor);
    }

    [Theory]
    [InlineData(VoucherType.Opening, "OP")]
    [InlineData(VoucherType.Journal, "JV")]
    [InlineData(VoucherType.Receipt, "RV")]
    [InlineData(VoucherType.Payment, "PV")]
    [InlineData(VoucherType.Contra, "CV")]
    [InlineData(VoucherType.Sales, "SL")]
    [InlineData(VoucherType.Purchase, "PU")]
    public void VoucherNumbering_uses_expected_prefixes(VoucherType type, string expected)
        => Assert.Equal(expected, VoucherNumbering.PrefixFor(type, false));

    [Fact]
    public void VoucherNumbering_uses_reversal_prefix()
        => Assert.Equal("REV", VoucherNumbering.PrefixFor(VoucherType.Journal, true));

    [Fact]
    public void VoucherNumbering_formats_four_digit_sequence()
    {
        Assert.Equal("JV-2026-0042", VoucherNumbering.Format("JV", 2026, 42));
        Assert.Equal("REV-2025-0001", VoucherNumbering.Format("REV", 2025, 1));
    }
}
