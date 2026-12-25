using System.Globalization;
using TheBook.Core;

namespace TheBook.Core.Tests;

public class KeyInputTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);
    private static readonly DateOnly Reference = new(2020, 4, 1);
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    [Theory]
    [InlineData("1-4", 2020, 4, 1)]
    [InlineData("15/4/20", 2020, 4, 15)]
    [InlineData("15-04-2020", 2020, 4, 15)]
    [InlineData("2020-04-15", 2020, 4, 15)]
    [InlineData("20200415", 2020, 4, 15)]
    [InlineData("15/4", 2020, 4, 15)]
    [InlineData("25 Dec 2026", 2026, 12, 25)]
    [InlineData("25 Dec", 2020, 12, 25)]
    public void Date_input_parses_short_keyboard_dates(string input, int year, int month, int day)
    {
        Assert.True(DateInput.TryParse(input, Today, Reference, out var date));
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Fact]
    public void Date_input_handles_today_and_relative_day_steps()
    {
        Assert.True(DateInput.TryParse("t", Today, Reference, out var today));
        Assert.Equal(Today, today);

        Assert.True(DateInput.TryParse("+", Today, Reference, out var next));
        Assert.Equal(Reference.AddDays(1), next);

        Assert.True(DateInput.TryParse("-", Today, Reference, out var previous));
        Assert.Equal(Reference.AddDays(-1), previous);

        Assert.True(DateInput.TryParse("+3", Today, Reference, out var plusThree));
        Assert.Equal(Reference.AddDays(3), plusThree);
    }

    [Fact]
    public void Date_input_rejects_impossible_dates()
    {
        Assert.False(DateInput.TryParse("31/2/2020", Today, Reference, out _));
        Assert.False(DateInput.TryParse("", Today, Reference, out _));
        Assert.False(DateInput.TryParse("not a date", Today, Reference, out _));
    }

    [Theory]
    [InlineData("1000", 100000)]
    [InlineData("1,25,000.50", 12500050)]
    [InlineData("1200+18%", 141600)]
    [InlineData("50000-10%", 4500000)]
    [InlineData("250*4", 100000)]
    [InlineData("(100+50)/3", 5000)]
    [InlineData("-500", -50000)]
    [InlineData("100+10%+10%", 12100)]
    public void Amount_expression_evaluates_arithmetic_in_minor_units(string input, long expected)
    {
        Assert.True(AmountExpression.TryEvaluateMinor(input, 2, India, out var minor));
        Assert.Equal(expected, minor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("10/0")]
    [InlineData("(10+2")]
    [InlineData("10+")]
    public void Amount_expression_rejects_invalid_input(string input)
    {
        Assert.False(AmountExpression.TryEvaluateMinor(input, 2, India, out _));
    }
}
