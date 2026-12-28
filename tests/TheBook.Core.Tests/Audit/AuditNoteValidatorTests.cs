using TheBook.Core.Audit;

namespace TheBook.Core.Tests;

public class AuditNoteValidatorTests
{
    private static AuditNote ValidNote() => new(
        Id: Guid.NewGuid(),
        Number: "ATT-2026-0001",
        Date: new DateOnly(2026, 6, 15),
        AccountId: null,
        VoucherId: null,
        FlowRunId: null,
        Reason: AuditReason.BalanceVerified,
        Narrative: "Bank balance verified against statement.",
        CreatedAt: new DateTimeOffset(2026, 6, 15, 10, 30, 0, TimeSpan.Zero));

    [Fact]
    public void Valid_general_note_passes()
    {
        var result = AuditNoteValidator.Validate(ValidNote());

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Valid_note_with_every_optional_reference_passes()
    {
        var note = ValidNote() with
        {
            AccountId = Guid.NewGuid(),
            VoucherId = Guid.NewGuid(),
            FlowRunId = Guid.NewGuid()
        };

        var result = AuditNoteValidator.Validate(note);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(AuditReason.RecurringStopped)]
    [InlineData(AuditReason.PatternChange)]
    [InlineData(AuditReason.BalanceVerified)]
    [InlineData(AuditReason.ClosingCheck)]
    [InlineData(AuditReason.Other)]
    public void Every_defined_reason_passes(AuditReason reason)
        => Assert.True(AuditNoteValidator.Validate(ValidNote() with { Reason = reason }).IsValid);

    [Fact]
    public void Undefined_reason_is_an_error()
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Reason = (AuditReason)99 });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("Unknown audit reason."));
    }

    [Fact]
    public void Empty_id_is_an_error()
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Id = Guid.Empty });

        Assert.Contains(result.Errors, e => e.Contains("id must not be empty"));
    }

    [Theory]
    [InlineData("ATT-2026-1")]
    [InlineData("att-2026-0001")]
    [InlineData("ATT-2026-0000")]
    [InlineData("")]
    [InlineData("note-1")]
    public void Malformed_number_is_an_error(string number)
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Number = number });

        Assert.Contains(result.Errors, e => e.Contains("ATT-YYYY-####"));
    }

    [Fact]
    public void Number_year_must_match_the_note_date_year()
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Number = "ATT-2025-0001" });

        Assert.Contains(result.Errors, e => e.Contains("year must match"));
    }

    [Fact]
    public void Default_date_is_an_error()
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Date = default });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("date is required"));
        // No cascade of a spurious year-mismatch error alongside the missing date.
        Assert.DoesNotContain(result.Errors, e => e.Contains("year must match"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void Missing_narrative_is_an_error(string? narrative)
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Narrative = narrative! });

        Assert.Contains(result.Errors, e => e.Contains("narrative is required"));
    }

    [Theory]
    [InlineData(" leading space")]
    [InlineData("trailing space ")]
    [InlineData(" both ")]
    public void Untrimmed_narrative_is_an_error(string narrative)
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { Narrative = narrative });

        Assert.Contains(result.Errors, e => e.Contains("leading or trailing whitespace"));
    }

    [Fact]
    public void Over_long_narrative_is_an_error()
    {
        var narrative = new string('x', AuditNoteValidator.MaxNarrativeLength + 1);

        var result = AuditNoteValidator.Validate(ValidNote() with { Narrative = narrative });

        Assert.Contains(result.Errors, e => e.Contains("at most"));
    }

    [Fact]
    public void Narrative_at_maximum_length_passes()
    {
        var narrative = new string('x', AuditNoteValidator.MaxNarrativeLength);

        var result = AuditNoteValidator.Validate(ValidNote() with { Narrative = narrative });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Default_created_at_is_an_error()
    {
        var result = AuditNoteValidator.Validate(ValidNote() with { CreatedAt = default });

        Assert.Contains(result.Errors, e => e.Contains("creation time is required"));
    }

    [Theory]
    [InlineData("AccountId")]
    [InlineData("VoucherId")]
    [InlineData("FlowRunId")]
    public void Empty_guid_references_are_errors(string property)
    {
        var note = property switch
        {
            "AccountId" => ValidNote() with { AccountId = Guid.Empty },
            "VoucherId" => ValidNote() with { VoucherId = Guid.Empty },
            _ => ValidNote() with { FlowRunId = Guid.Empty },
        };

        var result = AuditNoteValidator.Validate(note);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("must not be empty"));
    }

    [Fact]
    public void Multiple_problems_are_all_reported_together()
    {
        var note = ValidNote() with
        {
            Id = Guid.Empty,
            Reason = (AuditReason)99,
            Narrative = "",
            CreatedAt = default
        };

        var result = AuditNoteValidator.Validate(note);

        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count >= 4);
    }

    [Fact]
    public void Null_note_throws()
        => Assert.Throws<ArgumentNullException>(() => AuditNoteValidator.Validate(null!));
}
