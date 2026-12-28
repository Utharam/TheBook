using TheBook.Core.Audit;

namespace TheBook.Core.Tests;

public class AuditReasonTests
{
    [Theory]
    [InlineData(AuditReason.RecurringStopped, "recurring_stopped", "Recurring stopped")]
    [InlineData(AuditReason.PatternChange, "pattern_change", "Pattern change")]
    [InlineData(AuditReason.BalanceVerified, "balance_verified", "Balance verified")]
    [InlineData(AuditReason.ClosingCheck, "closing_check", "Closing check")]
    [InlineData(AuditReason.Other, "other", "Other")]
    public void Codes_and_labels_are_stable(AuditReason reason, string code, string label)
    {
        Assert.Equal(code, AuditReasonCodes.Code(reason));
        Assert.Equal(label, AuditReasonCodes.DisplayLabel(reason));
    }

    [Theory]
    [InlineData("recurring_stopped", AuditReason.RecurringStopped)]
    [InlineData("pattern_change", AuditReason.PatternChange)]
    [InlineData("balance_verified", AuditReason.BalanceVerified)]
    [InlineData("closing_check", AuditReason.ClosingCheck)]
    [InlineData("other", AuditReason.Other)]
    public void TryParseCode_round_trips_every_code(string code, AuditReason expected)
    {
        Assert.True(AuditReasonCodes.TryParseCode(code, out var actual));
        Assert.Equal(expected, actual);
        Assert.Equal(expected, AuditReasonCodes.ParseCode(code));
    }

    [Fact]
    public void Every_defined_reason_round_trips()
    {
        foreach (var reason in Enum.GetValues<AuditReason>())
        {
            Assert.True(AuditReasonCodes.TryParseCode(AuditReasonCodes.Code(reason), out var parsed));
            Assert.Equal(reason, parsed);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Recurring_Stopped")]
    [InlineData("RECURRING_STOPPED")]
    [InlineData(" recurring_stopped")]
    [InlineData("recurring_stopped ")]
    [InlineData("recurring-stopped")]
    [InlineData("unknown")]
    public void TryParseCode_rejects_non_exact_codes(string? code)
        => Assert.False(AuditReasonCodes.TryParseCode(code, out _));

    [Fact]
    public void ParseCode_throws_for_unknown_code()
        => Assert.Throws<FormatException>(() => AuditReasonCodes.ParseCode("nope"));

    [Fact]
    public void ParseCode_throws_for_null()
        => Assert.Throws<ArgumentNullException>(() => AuditReasonCodes.ParseCode(null!));

    [Fact]
    public void Code_throws_for_undefined_reason()
        => Assert.Throws<ArgumentOutOfRangeException>(() => AuditReasonCodes.Code((AuditReason)99));

    [Fact]
    public void DisplayLabel_throws_for_undefined_reason()
        => Assert.Throws<ArgumentOutOfRangeException>(() => AuditReasonCodes.DisplayLabel((AuditReason)99));
}
