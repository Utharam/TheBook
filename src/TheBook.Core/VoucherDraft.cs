namespace TheBook.Core;

/// <summary>
/// A signed line before persistence: negative minor units are debits, positive are credits.
/// </summary>
public sealed record VoucherLineDraft(Guid AccountId, long AmountMinor, string? Memo);

public sealed record VoucherDraft(
    VoucherType Type,
    DateOnly Date,
    string? Narration,
    string? Reference,
    IReadOnlyList<VoucherLineDraft> Lines);
