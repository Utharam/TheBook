using System.Globalization;
using TheBook.Core;

namespace TheBook.Core.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData("12.345", 2, 1235)]
    [InlineData("12.344", 2, 1234)]
    [InlineData("0.005", 2, 1)]
    public void FromMajor_rounds_at_input_boundary(string major, int scale, long expected)
        => Assert.Equal(expected, Money.FromMajor(decimal.Parse(major, CultureInfo.InvariantCulture), scale, "USD").MinorUnits);

    [Fact]
    public void Add_rejects_currency_mismatch()
        => Assert.Throws<ArgumentException>(() =>
            Money.Zero(2, "USD").Add(Money.Zero(2, "EUR")));

    [Fact]
    public void Negate_flips_sign()
        => Assert.Equal(-1234, Money.FromMajor(12.34m, 2, "USD").Negate().MinorUnits);

    [Fact]
    public void FromMajor_rejects_unsupported_scale()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Money.FromMajor(1m, -1, "USD"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Money.FromMajor(1m, 5, "USD"));
    }

    [Fact]
    public void Add_rejects_scale_mismatch()
        => Assert.Throws<ArgumentException>(() => Money.Zero(2, "USD").Add(Money.Zero(3, "USD")));

    [Fact]
    public void Add_combines_minor_units_and_preserves_scale_and_currency()
    {
        var sum = Money.FromMajor(12.34m, 2, "USD").Add(Money.FromMajor(5.66m, 2, "USD"));

        Assert.Equal(1800, sum.MinorUnits);
        Assert.Equal(2, sum.Scale);
        Assert.Equal("USD", sum.Currency);
    }

    [Fact]
    public void Negate_is_checked()
        => Assert.Throws<OverflowException>(() => new Money(long.MinValue, 2, "USD").Negate());

    [Fact]
    public void Zero_has_no_minor_units()
    {
        var zero = Money.Zero(3, "EUR");

        Assert.Equal(0, zero.MinorUnits);
        Assert.Equal(3, zero.Scale);
        Assert.Equal("EUR", zero.Currency);
    }

    [Fact]
    public void ToMajor_converts_minor_units_to_decimal()
        => Assert.Equal(12.34m, Money.FromMajor(12.34m, 2, "USD").ToMajor());

    [Fact]
    public void Format_uses_culture_and_scale()
        => Assert.Equal("1,234.50", Money.FromMajor(1234.5m, 2, "USD").Format(CultureInfo.InvariantCulture));
}
