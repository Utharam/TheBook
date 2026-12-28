namespace TheBook.Core.Audit;

/// <summary>
/// An append-only audit note explaining why something happened or that a balance
/// was verified. A note has no ledger impact: it is never posted as a voucher line
/// and never changes a balance. Corrections are made with follow-up notes, never
/// by editing a recorded note.
/// </summary>
public sealed record AuditNote(
    Guid Id,
    string Number,
    DateOnly Date,
    Guid? AccountId,
    Guid? VoucherId,
    Guid? FlowRunId,
    AuditReason Reason,
    string Narrative,
    DateTimeOffset CreatedAt);
