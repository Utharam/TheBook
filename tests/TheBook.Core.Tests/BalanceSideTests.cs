using TheBook.Core;

namespace TheBook.Core.Tests;

public class BalanceSideTests
{
    [Fact]
    public void A_negative_signed_balance_is_a_debit_magnitude()
    {
        var (magnitude, side) = BalanceSide.FromSigned(-12345);

        Assert.Equal(12345, magnitude);
        Assert.Equal("Dr", side);
    }

    [Fact]
    public void A_positive_signed_balance_is_a_credit_magnitude()
    {
        var (magnitude, side) = BalanceSide.FromSigned(60000);

        Assert.Equal(60000, magnitude);
        Assert.Equal("Cr", side);
    }

    [Fact]
    public void A_zero_balance_has_no_side()
    {
        var (magnitude, side) = BalanceSide.FromSigned(0);

        Assert.Equal(0, magnitude);
        Assert.Equal(string.Empty, side);
    }

    [Fact]
    public void Signed_balances_resolve_the_same_way_for_every_account_type()
    {
        // The signed convention is type-independent: negative is always a debit
        // balance and positive is always a credit balance, so a contra balance
        // (an asset in credit) shows on the opposite side without special cases.
        Assert.Equal("Dr", BalanceSide.FromSigned(-1).Side);
        Assert.Equal("Cr", BalanceSide.FromSigned(1).Side);
    }
}
