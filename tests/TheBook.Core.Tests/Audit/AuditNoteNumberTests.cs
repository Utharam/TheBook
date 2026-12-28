using TheBook.Core.Audit;

namespace TheBook.Core.Tests;

public class AuditNoteNumberTests
{
    [Theory]
    [InlineData(2026, 1, "ATT-2026-0001")]
    [InlineData(2026, 7, "ATT-2026-0007")]
    [InlineData(2026, 42, "ATT-2026-0042")]
    [InlineData(1999, 9999, "ATT-1999-9999")]
    [InlineData(999, 5, "ATT-0999-0005")]
    public void Format_zero_pads_year_and_sequence(int year, int sequence, string expected)
        => Assert.Equal(expected, AuditNoteNumber.Format(year, sequence));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10000, 1)]
    [InlineData(-1, 1)]
    [InlineData(2026, 0)]
    [InlineData(2026, 10000)]
    [InlineData(2026, -3)]
    public void Format_rejects_out_of_range_year_or_sequence(int year, int sequence)
        => Assert.Throws<ArgumentOutOfRangeException>(() => AuditNoteNumber.Format(year, sequence));

    [Theory]
    [InlineData("ATT-2026-0001", 2026, 1)]
    [InlineData("ATT-2026-0042", 2026, 42)]
    [InlineData("ATT-0999-9999", 999, 9999)]
    public void Parse_reads_year_and_sequence(string value, int year, int sequence)
    {
        Assert.True(AuditNoteNumber.TryParse(value, out var parsedYear, out var parsedSequence));
        Assert.Equal(year, parsedYear);
        Assert.Equal(sequence, parsedSequence);
        Assert.Equal((year, sequence), AuditNoteNumber.Parse(value));
        Assert.True(AuditNoteNumber.IsValid(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("att-2026-0001")]
    [InlineData("ATT-2026-001")]
    [InlineData("ATT-2026-00001")]
    [InlineData("ATT-26-0001")]
    [InlineData("ATT-2026-0000")]
    [InlineData("ATT-0000-0001")]
    [InlineData("ATT2026-0001")]
    [InlineData("ATT_2026_0001")]
    [InlineData(" ATT-2026-0001")]
    [InlineData("ATT-2026-0001 ")]
    [InlineData("ATT-2026-00A1")]
    [InlineData("ATT-202A-0001")]
    [InlineData("ATT-2026-0001\n")]
    [InlineData("XYZ-2026-0001")]
    public void TryParse_rejects_anything_but_the_exact_format(string? value)
    {
        Assert.False(AuditNoteNumber.TryParse(value, out _, out _));
        Assert.False(AuditNoteNumber.IsValid(value));
    }

    [Fact]
    public void Parse_throws_format_exception_for_invalid_number()
        => Assert.Throws<FormatException>(() => AuditNoteNumber.Parse("ATT-2026-1"));

    [Fact]
    public void Parse_throws_for_null()
        => Assert.Throws<ArgumentNullException>(() => AuditNoteNumber.Parse(null!));

    [Fact]
    public void Next_returns_first_number_for_year_with_no_existing_numbers()
        => Assert.Equal("ATT-2026-0001", AuditNoteNumber.Next(Array.Empty<string?>(), 2026));

    [Fact]
    public void Next_is_one_past_the_highest_used_sequence()
    {
        Assert.Equal(
            "ATT-2026-0008",
            AuditNoteNumber.Next(new[] { "ATT-2026-0001", "ATT-2026-0007", "ATT-2026-0003" }, 2026));
    }

    [Fact]
    public void Next_does_not_fill_gaps()
        => Assert.Equal(
            "ATT-2026-0004",
            AuditNoteNumber.Next(new[] { "ATT-2026-0001", "ATT-2026-0003" }, 2026));

    [Fact]
    public void Next_ignores_other_years_malformed_entries_and_nulls()
    {
        Assert.Equal(
            "ATT-2026-0003",
            AuditNoteNumber.Next(
                new string?[]
                {
                    "ATT-2025-9999",
                    "ATT-2027-0009",
                    "garbage",
                    "ATT-2026-2",
                    null,
                    "",
                    "ATT-2026-0002",
                },
                2026));
    }

    [Fact]
    public void Next_throws_when_the_year_sequence_is_exhausted()
        => Assert.Throws<InvalidOperationException>(() =>
            AuditNoteNumber.Next(new[] { "ATT-2026-9999" }, 2026));

    [Fact]
    public void Next_throws_for_out_of_range_year()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditNoteNumber.Next(Array.Empty<string?>(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditNoteNumber.Next(Array.Empty<string?>(), 10000));
    }

    [Fact]
    public void Next_throws_for_null_existing_numbers()
        => Assert.Throws<ArgumentNullException>(() => AuditNoteNumber.Next(null!, 2026));

    [Fact]
    public void Format_then_parse_round_trips_at_the_bounds()
    {
        foreach (var (year, sequence) in new[] { (1, 1), (2026, 9999), (9999, 1234) })
        {
            var formatted = AuditNoteNumber.Format(year, sequence);
            Assert.Equal((year, sequence), AuditNoteNumber.Parse(formatted));
        }
    }
}
