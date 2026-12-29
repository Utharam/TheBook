using TheBook.Core.Bills;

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

/// <summary>
/// A posted bill allocation attached to a voucher line. Amounts share the
/// line's sign convention (negative = Debit, positive = Credit). Bill metadata
/// is joined from <c>bills</c> on load and is null only for <c>OnAccount</c>
/// allocations (which have no bill).
/// </summary>
public sealed record VoucherLineBillAllocation(
    Guid Id,
    BillAllocationType Type,
    long AmountMinor,
    Guid? BillId,
    string? BillNumber,
    DateOnly? BillDate,
    DateOnly? DueDate,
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
    IReadOnlyList<VoucherLineCostAllocation>? CostAllocations = null,
    IReadOnlyList<VoucherLineBillAllocation>? BillAllocations = null);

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
