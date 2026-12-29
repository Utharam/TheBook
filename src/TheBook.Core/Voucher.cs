namespace TheBook.Core;

public sealed record VoucherLine(
    Guid Id,
    Guid VoucherId,
    Guid AccountId,
    long AmountMinor,
    string? Memo,
    int SortOrder,
    string? CurrencyCode = null,
    string? FxRate = null,
    long? FxAmountMinor = null,
    int? FxScale = null);

public sealed record Voucher(
    Guid Id,
    VoucherType Type,
    string Number,
    DateOnly Date,
    string? Narration,
    string? Reference,
    Guid? FlowRunId,
    Guid? ReversalOfId,
    bool IsReversal,
    bool IsReversed,
    IReadOnlyList<VoucherLine> Lines);
