namespace TheBook.Core.Audit;

/// <summary>
/// Why an audit note was recorded. Persisted using the stable snake_case codes
/// exposed by <see cref="AuditReasonCodes"/>; never rename a code, only add new reasons.
/// </summary>
public enum AuditReason
{
    RecurringStopped,
    PatternChange,
    BalanceVerified,
    ClosingCheck,
    Other
}

/// <summary>
/// Stable persisted codes and display labels for <see cref="AuditReason"/>.
/// </summary>
public static class AuditReasonCodes
{
    /// <summary>Returns the stable persisted code for a reason (for example <c>recurring_stopped</c>).</summary>
    public static string Code(AuditReason reason) => reason switch
    {
        AuditReason.RecurringStopped => "recurring_stopped",
        AuditReason.PatternChange => "pattern_change",
        AuditReason.BalanceVerified => "balance_verified",
        AuditReason.ClosingCheck => "closing_check",
        AuditReason.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown audit reason.")
    };

    /// <summary>Returns the human-readable label for a reason.</summary>
    public static string DisplayLabel(AuditReason reason) => reason switch
    {
        AuditReason.RecurringStopped => "Recurring stopped",
        AuditReason.PatternChange => "Pattern change",
        AuditReason.BalanceVerified => "Balance verified",
        AuditReason.ClosingCheck => "Closing check",
        AuditReason.Other => "Other",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown audit reason.")
    };

    /// <summary>
    /// Parses a persisted code. Matching is exact and case-sensitive; unknown codes return <see langword="false"/>.
    /// </summary>
    public static bool TryParseCode(string? code, out AuditReason reason)
    {
        switch (code)
        {
            case "recurring_stopped":
                reason = AuditReason.RecurringStopped;
                return true;
            case "pattern_change":
                reason = AuditReason.PatternChange;
                return true;
            case "balance_verified":
                reason = AuditReason.BalanceVerified;
                return true;
            case "closing_check":
                reason = AuditReason.ClosingCheck;
                return true;
            case "other":
                reason = AuditReason.Other;
                return true;
            default:
                reason = default;
                return false;
        }
    }

    /// <summary>Parses a persisted code, throwing <see cref="FormatException"/> for unknown codes.</summary>
    public static AuditReason ParseCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return TryParseCode(code, out var reason)
            ? reason
            : throw new FormatException($"Unknown audit reason code '{code}'.");
    }
}
