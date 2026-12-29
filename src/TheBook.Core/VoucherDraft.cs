namespace TheBook.Core;

/// <summary>
/// A signed line before persistence: negative minor units are debits, positive are credits.
/// <see cref="AmountMinor"/> is always in the book's base currency. A foreign-currency
/// line also carries its currency code, original foreign amount/scale, and the
/// invariant decimal rate expressed as base-currency units per 1 foreign unit.
/// </summary>
public sealed record VoucherLineDraft(
    Guid AccountId,
    long AmountMinor,
    string? Memo,
    string? CurrencyCode = null,
    string? FxRate = null,
    long? FxAmountMinor = null,
    int? FxScale = null);

public sealed record VoucherDraft(
    VoucherType Type,
    DateOnly Date,
    string? Narration,
    string? Reference,
    IReadOnlyList<VoucherLineDraft> Lines);
