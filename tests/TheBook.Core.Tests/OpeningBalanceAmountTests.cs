using System.Globalization;
using TheBook.Core;

namespace TheBook.Core.Tests;

public sealed class OpeningBalanceAmountTests
{
    private static readonly IFormatProvider Culture = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData("1,250.50", 2, 125050)]
    [InlineData("0", 2, 0)]
    [InlineData("1,000", 0, 1000)]
    [InlineData("0.0001", 4, 1)]
    [InlineData(" 12.30 ", 2, 1230)]
    public void Valid_amounts_become_minor_units(string text, int scale, long expected)
    {
        Assert.True(OpeningBalanceAmount.TryParseMinor(text, scale, Culture, out var minor));
        Assert.Equal(expected, minor);
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("abc", 2)]
    [InlineData("-5", 2)]
    [InlineData("1.234", 2)] // More precision than the book supports.
    [InlineData("999999999999999999999", 2)] // Overflow.
    public void Invalid_amounts_are_rejected(string text, int scale)
    {
        Assert.False(OpeningBalanceAmount.TryParseMinor(text, scale, Culture, out var minor));
        Assert.Equal(0, minor);
    }

    [Fact]
    public void Scale_is_validated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OpeningBalanceAmount.TryParseMinor("1", 5, Culture, out _));
    }
}
