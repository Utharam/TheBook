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
