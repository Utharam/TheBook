namespace TheBook.Core.Bills;

/// <summary>
/// Signed open-balance totals grouped by ageing bucket.
/// Negative minor units are debits; positive are credits.
/// </summary>
public sealed record BillAgeingTotals(
    long NotDueMinor,
    long Days0To30Minor,
    long Days31To60Minor,
    long Days61To90Minor,
    long Over90DaysMinor)
{
    /// <summary>Empty zeroed ageing totals.</summary>
    public static BillAgeingTotals Zero { get; } = new(0, 0, 0, 0, 0);

    /// <summary>Signed sum across all five ageing buckets.</summary>
    public long TotalMinor => checked(
        (long)((Int128)NotDueMinor + Days0To30Minor + Days31To60Minor + Days61To90Minor + Over90DaysMinor));

    /// <summary>Returns the signed total for a single bucket.</summary>
    public long GetBucket(BillAgeingBucket bucket) => bucket switch
    {
        BillAgeingBucket.NotDue => NotDueMinor,
        BillAgeingBucket.Days0To30 => Days0To30Minor,
        BillAgeingBucket.Days31To60 => Days31To60Minor,
        BillAgeingBucket.Days61To90 => Days61To90Minor,
        BillAgeingBucket.Over90Days => Over90DaysMinor,
        _ => throw new ArgumentOutOfRangeException(nameof(bucket), bucket, "Unknown ageing bucket.")
    };
}

/// <summary>
/// Derived open-balance state of one bill as of a specific date.
/// </summary>
public sealed record BillOutstandingRow(
    Guid BillId,
    Guid AccountId,
    string BillNumber,
    DateOnly BillDate,
    DateOnly? DueDate,
    DateOnly EffectiveDueDate,
    long OriginalAmountMinor,
    long SettledAmountMinor,
    long OpenBalanceMinor,
    int OverdueDays,
    BillAgeingBucket AgeingBucket);

/// <summary>
/// Derived bill-by-bill outstanding position for a single account as of <paramref name="AsOf"/>.
/// Invariant: <c>OpenBillsTotalMinor + OnAccountMinor == NetOutstandingMinor == SUM(allocations on/before AsOf)</c>
/// and <c>Ageing.TotalMinor == OpenBillsTotalMinor</c>.
/// </summary>
public sealed record AccountBillOutstanding(
    Guid AccountId,
    DateOnly AsOf,
    IReadOnlyList<BillOutstandingRow> Bills,
    long OpenBillsTotalMinor,
    long OnAccountMinor,
    long NetOutstandingMinor,
    BillAgeingTotals Ageing);

/// <summary>
/// Pure, clock-free, database-free calculator for derived bill open balances and ageing buckets.
/// </summary>
/// <remarks>
/// Derived open balance follows the append-only design in §2.5: all posted allocations for the bill
/// (<c>NewRef</c>, <c>AgainstRef</c>, and any mirrored reversal rows) with <c>VoucherDate &lt;= asOf</c>
/// are supplied in <c>allocations</c>, and each bill's open balance is <c>SUM(alloc.AmountMinor)</c>.
/// Negative amounts are debits; positive amounts are credits. Settlements and advances carry the
/// opposite sign to the bill they settle, so <c>open = billAmount + settlements</c>.
/// Effective due date defaults to <c>BillDate</c> when <c>DueDate</c> is null.
/// </remarks>
public static class BillOutstandingCalculator
{
    /// <summary>
    /// Classifies overdue days and ageing bucket using inclusive boundaries:
    /// Not Due (&lt; 0), 0-30 (0..30), 31-60 (31..60), 61-90 (61..90), 90+ (&gt;= 91).
    /// </summary>
    public static (int OverdueDays, BillAgeingBucket Bucket) ClassifyAgeing(DateOnly asOf, DateOnly effectiveDueDate)
    {
        var days = asOf.DayNumber - effectiveDueDate.DayNumber;
        if (days < 0)
            return (0, BillAgeingBucket.NotDue);
        if (days <= 30)
            return (days, BillAgeingBucket.Days0To30);
        if (days <= 60)
            return (days, BillAgeingBucket.Days31To60);
        if (days <= 90)
            return (days, BillAgeingBucket.Days61To90);
        return (days, BillAgeingBucket.Over90Days);
    }

    /// <summary>
    /// Calculates derived open balances, On Account total, and ageing buckets for one account as of
    /// <paramref name="asOf"/>. Bills are sorted deterministically by effective due date, bill date,
    /// bill number (case-insensitive), then bill id.
    /// </summary>
    public static AccountBillOutstanding CalculateForAccount(
        DateOnly asOf,
        Guid accountId,
        IReadOnlyList<BillInfo> bills,
        IReadOnlyList<BillAllocationEntry> allocations,
        bool includeSettled = false)
    {
        ArgumentNullException.ThrowIfNull(bills);
        ArgumentNullException.ThrowIfNull(allocations);

        var billsById = new Dictionary<Guid, BillInfo>();
        foreach (var bill in bills)
        {
            if (bill.AccountId != accountId)
                continue;
            if (!billsById.TryAdd(bill.Id, bill))
                throw new InvalidOperationException($"Duplicate bill id '{bill.Id}' for account '{accountId}'.");
        }

        var openByBill = new Dictionary<Guid, Int128>();
        var hasAllocationByBill = new HashSet<Guid>();
        Int128 onAccount = 0;

        foreach (var entry in allocations)
        {
            if (entry.AccountId != accountId || entry.VoucherDate > asOf)
                continue;

            if (entry.Type == BillAllocationType.OnAccount)
            {
                if (entry.BillId is not null)
                {
                    throw new InvalidOperationException(
                        $"OnAccount allocation '{entry.Id}' must have a null bill id.");
                }

                onAccount += entry.AmountMinor;
                continue;
            }

            if (entry.BillId is not Guid billId || billId == Guid.Empty)
            {
                throw new InvalidOperationException(
                    $"Allocation '{entry.Id}' of type '{BillAllocationTypeCodes.Code(entry.Type)}' requires a bill id.");
            }

            if (!billsById.ContainsKey(billId))
            {
                throw new InvalidOperationException(
                    $"Allocation '{entry.Id}' references bill '{billId}' which does not exist for account '{accountId}'.");
            }

            hasAllocationByBill.Add(billId);
            openByBill[billId] = openByBill.TryGetValue(billId, out var current)
                ? current + entry.AmountMinor
                : entry.AmountMinor;
        }

        var rows = new List<BillOutstandingRow>();
        Int128 openBillsTotal = 0;
        Int128 notDue = 0;
        Int128 d0To30 = 0;
        Int128 d31To60 = 0;
        Int128 d61To90 = 0;
        Int128 over90 = 0;

        foreach (var bill in billsById.Values)
        {
            var hasActivity = hasAllocationByBill.Contains(bill.Id);
            if (!hasActivity && (!includeSettled || bill.BillDate > asOf))
                continue;

            var open = openByBill.TryGetValue(bill.Id, out var value) ? value : 0;
            if (open == 0 && !includeSettled)
                continue;

            var effectiveDue = bill.DueDate ?? bill.BillDate;
            var (overdueDays, bucket) = ClassifyAgeing(asOf, effectiveDue);
            var settled = open - bill.OriginalAmountMinor;

            rows.Add(new BillOutstandingRow(
                bill.Id,
                bill.AccountId,
                bill.BillNumber,
                bill.BillDate,
                bill.DueDate,
                effectiveDue,
                bill.OriginalAmountMinor,
                checked((long)settled),
                checked((long)open),
                overdueDays,
                bucket));

            openBillsTotal += open;
            switch (bucket)
            {
                case BillAgeingBucket.NotDue:
                    notDue += open;
                    break;
                case BillAgeingBucket.Days0To30:
                    d0To30 += open;
                    break;
                case BillAgeingBucket.Days31To60:
                    d31To60 += open;
                    break;
                case BillAgeingBucket.Days61To90:
                    d61To90 += open;
                    break;
                case BillAgeingBucket.Over90Days:
                    over90 += open;
                    break;
            }
        }

        rows.Sort(static (a, b) =>
        {
            var byDue = a.EffectiveDueDate.CompareTo(b.EffectiveDueDate);
            if (byDue != 0) return byDue;

            var byBillDate = a.BillDate.CompareTo(b.BillDate);
            if (byBillDate != 0) return byBillDate;

            var byNumber = StringComparer.OrdinalIgnoreCase.Compare(a.BillNumber, b.BillNumber);
            if (byNumber != 0) return byNumber;

            return a.BillId.CompareTo(b.BillId);
        });

        var ageing = new BillAgeingTotals(
            checked((long)notDue),
            checked((long)d0To30),
            checked((long)d31To60),
            checked((long)d61To90),
            checked((long)over90));

        var openTotalLong = checked((long)openBillsTotal);
        var onAccountLong = checked((long)onAccount);
        var netTotalLong = checked((long)(openBillsTotal + onAccount));

        return new AccountBillOutstanding(
            accountId,
            asOf,
            rows,
            openTotalLong,
            onAccountLong,
            netTotalLong,
            ageing);
    }
}
