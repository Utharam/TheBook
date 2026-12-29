using System.Globalization;

namespace TheBook.Core.Tests;

public sealed class FxConversionTests
{
    [Fact]
    public void Converts_foreign_minor_units_at_base_units_per_foreign_unit()
    {
        // 100.00 USD at 83.5025 INR per USD = 8,350.25 INR.
        Assert.Equal(835025, FxConversion.ToBaseMinor(10000, 2, 83.5025m, 2));
        Assert.Equal(-835025, FxConversion.ToBaseMinor(-10000, 2, 83.5025m, 2));
    }

    [Theory]
    [InlineData(1, 0, "0.5", 0, 1)]
    [InlineData(-1, 0, "0.5", 0, -1)]
    [InlineData(5, 0, "0.5", 0, 3)]
    [InlineData(-5, 0, "0.5", 0, -3)]
    [InlineData(1, 0, "0.4", 0, 0)]
    [InlineData(-1, 0, "0.4", 0, 0)]
    [InlineData(1, 2, "0.5", 2, 1)]
    [InlineData(-1, 2, "0.5", 2, -1)]
    [InlineData(1, 2, "0.005", 0, 0)]
    [InlineData(100, 1, "0.05", 0, 1)]
    public void Rounds_half_away_from_zero(
        long fxAmountMinor, int fxScale, string rate, int baseScale, long expected)
    {
        var fxRate = decimal.Parse(rate, CultureInfo.InvariantCulture);

        Assert.Equal(expected, FxConversion.ToBaseMinor(fxAmountMinor, fxScale, fxRate, baseScale));
    }

    [Theory]
    [InlineData(0, 123, 18450)]
    [InlineData(1, 1234, 18510)]
    [InlineData(2, 12345, 18518)]
    [InlineData(3, 123450, 18518)]
    [InlineData(4, 1234500, 18518)]
    public void Supports_foreign_scales_zero_through_four(int fxScale, long fxAmountMinor, long expected)
    {
        Assert.Equal(expected, FxConversion.ToBaseMinor(fxAmountMinor, fxScale, 1.5m, 2));
        Assert.Equal(-expected, FxConversion.ToBaseMinor(-fxAmountMinor, fxScale, 1.5m, 2));
    }

    [Theory]
    [InlineData(0, 185)]
    [InlineData(1, 1852)]
    [InlineData(2, 18518)]
    [InlineData(3, 185175)]
    [InlineData(4, 1851750)]
    public void Supports_base_scales_zero_through_four(int baseScale, long expected)
    {
        Assert.Equal(expected, FxConversion.ToBaseMinor(12345, 2, 1.5m, baseScale));
        Assert.Equal(-expected, FxConversion.ToBaseMinor(-12345, 2, 1.5m, baseScale));
    }

    [Fact]
    public void Preserves_sign_symmetry()
    {
        foreach (var amount in new long[] { 1, 7, 999, 123456789 })
        {
            var positive = FxConversion.ToBaseMinor(amount, 2, 83.5025m, 2);
            var negative = FxConversion.ToBaseMinor(-amount, 2, 83.5025m, 2);

            Assert.True(positive > 0);
            Assert.Equal(-positive, negative);
        }
    }

    [Fact]
    public void Throws_overflow_for_large_values()
    {
        Assert.Throws<OverflowException>(
            () => FxConversion.ToBaseMinor(long.MaxValue, 0, 2m, 0));
        Assert.Throws<OverflowException>(
            () => FxConversion.ToBaseMinor(long.MinValue, 0, 2m, 0));
        Assert.Throws<OverflowException>(
            () => FxConversion.ToBaseMinor(long.MaxValue, 0, 1m, 2));
        Assert.Throws<OverflowException>(
            () => FxConversion.ToBaseMinor(1, 0, decimal.MaxValue, 2));
    }

    [Theory]
    [InlineData(0, 2, "1.0", 2)]
    [InlineData(1, -1, "1.0", 2)]
    [InlineData(1, 5, "1.0", 2)]
    [InlineData(1, 2, "1.0", -1)]
    [InlineData(1, 2, "1.0", 5)]
    public void Rejects_invalid_arguments(long fxAmountMinor, int fxScale, string rate, int baseScale)
    {
        var fxRate = decimal.Parse(rate, CultureInfo.InvariantCulture);

        Assert.ThrowsAny<ArgumentException>(
            () => FxConversion.ToBaseMinor(fxAmountMinor, fxScale, fxRate, baseScale));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0.01")]
    public void Rejects_non_positive_rate(string rate)
    {
        var fxRate = decimal.Parse(rate, CultureInfo.InvariantCulture);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => FxConversion.ToBaseMinor(100, 2, fxRate, 2));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("+1.5", true)]
    [InlineData("83.5025", true)]
    [InlineData("0.0001", true)]
    [InlineData(" 2.5 ", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("abc", false)]
    [InlineData("83,5025", false)]
    [InlineData("1,234.5", false)]
    public void Parses_positive_invariant_rates_only(string text, bool expected)
    {
        Assert.Equal(expected, FxConversion.TryParseRate(text, out _));
    }

    [Fact]
    public void Null_rate_is_rejected()
    {
        Assert.False(FxConversion.TryParseRate(null, out _));
        Assert.Throws<FormatException>(() => FxConversion.ParseRate(null));
    }

    [Fact]
    public void Format_and_parse_rate_use_invariant_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("83.5025", FxConversion.FormatRate(83.5025m));
            Assert.Equal(83.5025m, FxConversion.ParseRate("83.5025"));
            Assert.Equal(0.0001m, FxConversion.ParseRate(FxConversion.FormatRate(0.0001m)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Format_rate_rejects_non_positive_values(string rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FxConversion.FormatRate(decimal.Parse(rate, CultureInfo.InvariantCulture)));
    }
}
