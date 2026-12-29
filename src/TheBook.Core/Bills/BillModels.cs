namespace TheBook.Core.Bills;

/// <summary>
/// Bill header metadata matching the <c>bills</c> schema.
/// Negative amounts are debits; positive amounts are credits (matching <see cref="BalanceSide"/>).
/// </summary>
public sealed record BillInfo(
    Guid Id,
    Guid AccountId,
    string BillNumber,
    DateOnly BillDate,
    DateOnly? DueDate,
    long OriginalAmountMinor);

/// <summary>
/// Lightweight reference to an existing bill and its current derived open balance,
/// passed to <see cref="BillAllocationValidator"/>.
/// </summary>
public sealed record BillRef(
    Guid Id,
    Guid AccountId,
    string BillNumber,
    long OpenBalanceMinor);

/// <summary>
/// A single bill allocation proposed on a voucher line before persistence.
/// </summary>
public sealed record BillAllocationInput(
    BillAllocationType Type,
    long AmountMinor,
    Guid? BillId = null,
    string? NewBillNumber = null,
    DateOnly? NewBillDate = null,
    DateOnly? NewDueDate = null);

/// <summary>
/// A posted bill allocation row enriched with its voucher line's account and date,
/// used by <see cref="BillOutstandingCalculator"/> and report builders.
/// </summary>
public sealed record BillAllocationEntry(
    Guid Id,
    Guid VoucherLineId,
    Guid AccountId,
    DateOnly VoucherDate,
    BillAllocationType Type,
    long AmountMinor,
    Guid? BillId = null);

/// <summary>
/// Ageing bucket relative to the bill's effective due date (<c>DueDate ?? BillDate</c>)
/// and the report <c>asOf</c> date. Boundaries are inclusive:
/// Not Due (&lt; 0 days), 0-30 (0..30), 31-60 (31..60), 61-90 (61..90), 90+ (&gt;= 91).
/// </summary>
public enum BillAgeingBucket
{
    NotDue,
    Days0To30,
    Days31To60,
    Days61To90,
    Over90Days
}

/// <summary>
/// Display labels for <see cref="BillAgeingBucket"/>.
/// </summary>
public static class BillAgeingBuckets
{
    /// <summary>Returns the concise column/pill label for an ageing bucket.</summary>
    public static string DisplayLabel(BillAgeingBucket bucket) => bucket switch
    {
        BillAgeingBucket.NotDue => "Not Due",
        BillAgeingBucket.Days0To30 => "0-30",
        BillAgeingBucket.Days31To60 => "31-60",
        BillAgeingBucket.Days61To90 => "61-90",
        BillAgeingBucket.Over90Days => "90+",
        _ => throw new ArgumentOutOfRangeException(nameof(bucket), bucket, "Unknown ageing bucket.")
    };
}
