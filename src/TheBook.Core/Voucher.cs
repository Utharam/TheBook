namespace TheBook.Core;

/// <summary>
/// A posted cost-centre split attached to a voucher line. Amounts share the
/// line's sign convention (negative = Debit, positive = Credit).
/// </summary>
public sealed record VoucherLineCostAllocation(
    Guid Id,
    Guid CostCentreId,
    long AmountMinor,
    int SortOrder);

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
    int? FxScale = null,
    IReadOnlyList<VoucherLineCostAllocation>? CostAllocations = null);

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
