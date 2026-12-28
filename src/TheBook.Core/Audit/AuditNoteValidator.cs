namespace TheBook.Core.Audit;

/// <summary>
/// Pure, UI-free validation of an <see cref="AuditNote"/> before it is persisted.
/// Returns the shared <see cref="ValidationResult"/> used across TheBook.Core.
/// </summary>
public static class AuditNoteValidator
{
    /// <summary>Maximum permitted narrative length, in characters.</summary>
    public const int MaxNarrativeLength = 2000;

    /// <summary>
    /// Validates a note: a non-empty id, an exact <c>ATT-YYYY-####</c> number whose
    /// year matches the note date, a real date, a defined reason, a non-empty trimmed
    /// narrative, a real creation time, and optional ids that are never
    /// <see cref="Guid.Empty"/> when present. All optionals may be null (a general note).
    /// </summary>
    public static ValidationResult Validate(AuditNote note)
    {
        ArgumentNullException.ThrowIfNull(note);

        var errors = new List<string>();

        if (note.Id == Guid.Empty)
            errors.Add("Audit note id must not be empty.");

        var numberParses = AuditNoteNumber.TryParse(note.Number, out var numberYear, out _);
        if (!numberParses)
            errors.Add("Audit note number must match ATT-YYYY-####.");
        else if (note.Date != default && numberYear != note.Date.Year)
            errors.Add("Audit note number year must match the note date year.");

        if (note.Date == default)
            errors.Add("Audit note date is required.");

        if (!Enum.IsDefined(note.Reason))
            errors.Add("Unknown audit reason.");

        if (string.IsNullOrWhiteSpace(note.Narrative))
            errors.Add("Audit note narrative is required.");
        else if (!string.Equals(note.Narrative, note.Narrative.Trim(), StringComparison.Ordinal))
            errors.Add("Audit note narrative must not have leading or trailing whitespace.");
        else if (note.Narrative.Length > MaxNarrativeLength)
            errors.Add($"Audit note narrative must be at most {MaxNarrativeLength} characters.");

        if (note.CreatedAt == default)
            errors.Add("Audit note creation time is required.");

        if (note.AccountId == Guid.Empty)
            errors.Add("Audit note account id must not be empty.");
        if (note.VoucherId == Guid.Empty)
            errors.Add("Audit note voucher id must not be empty.");
        if (note.FlowRunId == Guid.Empty)
            errors.Add("Audit note flow run id must not be empty.");

        return new ValidationResult(errors.Count == 0, errors);
    }
}
