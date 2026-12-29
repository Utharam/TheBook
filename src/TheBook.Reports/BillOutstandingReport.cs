using TheBook.Core;
using TheBook.Core.Bills;

namespace TheBook.Reports;

/// <summary>
/// Minimal account metadata needed to shape a bill-by-bill outstanding report without a database.
/// </summary>
public sealed record BillAccountInfo(
    Guid AccountId,
    string Code,
    string Name,
    AccountType Type);

/// <summary>
/// Optional filters for <see cref="BillOutstandingReportBuilder"/>.
/// </summary>
/// <param name="AsOf">Snapshot date; allocations after this date are excluded.</param>
/// <param name="AccountIds">Optional subset of accounts to include.</param>
/// <param name="AccountType">Optional filter by account type (for example Asset for receivables, Liability for payables).</param>
/// <param name="Bucket">Optional filter to show only bills falling in a single ageing bucket. Note that <c>OnAccountMinor</c> is unbucketed.</param>
/// <param name="IncludeSettled">When true, includes bills with zero open balance (and accounts with zero outstanding).</param>
public sealed record BillOutstandingFilter(
    DateOnly AsOf,
    IReadOnlyCollection<Guid>? AccountIds = null,
    AccountType? AccountType = null,
    BillAgeingBucket? Bucket = null,
    bool IncludeSettled = false);

/// <summary>
/// Per-account outstanding bills, On Account balance, unreconciled ledger
/// movement, and ageing totals. <see cref="NetOutstandingMinor"/> includes
/// unreconciled ledger movement so it equals the ledger closing balance of the
/// bill-wise account when the caller supplies ledger closings.
/// </summary>
public sealed record AccountBillOutstandingReportRow(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    AccountType AccountType,
    IReadOnlyList<BillOutstandingRow> Bills,
    long OpenBillsTotalMinor,
    long OnAccountMinor,
    long NetOutstandingMinor,
    BillAgeingTotals Ageing,
    long UnreconciledMinor = 0)
{
    /// <summary>Ledger closing balance implied by bills, On Account, and unreconciled movement.</summary>
    public long LedgerClosingMinor => checked((long)(
        (Int128)OpenBillsTotalMinor + OnAccountMinor + UnreconciledMinor));
}

/// <summary>
/// Complete pure bill-by-bill outstanding report across all matching accounts.
/// When <see cref="BillOutstandingFilter.Bucket"/> is null,
/// <c>OpenBillsTotalMinor + OnAccountTotalMinor + UnreconciledTotalMinor == NetOutstandingTotalMinor</c>,
/// which equals the ledger closing balance of included bill-wise accounts when
/// ledger closings are supplied to the builder. Without ledger closings,
/// unreconciled movement is zero and net outstanding equals the sum of bill
/// allocations on or before <paramref name="AsOf"/>.
/// </summary>
public sealed record BillOutstandingReport(
    DateOnly AsOf,
    IReadOnlyList<AccountBillOutstandingReportRow> Accounts,
    long OpenBillsTotalMinor,
    long OnAccountTotalMinor,
    long NetOutstandingTotalMinor,
    BillAgeingTotals AgeingTotals,
    long UnreconciledTotalMinor = 0);

/// <summary>
/// Pure, database-free report builder for Receivables/Payables bill-by-bill outstanding and ageing totals.
/// </summary>
public static class BillOutstandingReportBuilder
{
    /// <summary>
    /// Builds a deterministically ordered bill outstanding report from preloaded account, bill,
    /// and allocation records. Ready to sit behind a Data-layer service in the next wave.
    /// </summary>
    public static BillOutstandingReport Build(
        IReadOnlyList<BillAccountInfo> accounts,
        IReadOnlyList<BillInfo> bills,
        IReadOnlyList<BillAllocationEntry> allocations,
        BillOutstandingFilter filter,
        IReadOnlyDictionary<Guid, long>? ledgerClosings = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(bills);
        ArgumentNullException.ThrowIfNull(allocations);
        ArgumentNullException.ThrowIfNull(filter);

        var accountFilter = filter.AccountIds is null ? null : new HashSet<Guid>(filter.AccountIds);
        var seenAccountIds = new HashSet<Guid>();
        var eligibleAccounts = new List<BillAccountInfo>();

        foreach (var account in accounts)
        {
            if (!seenAccountIds.Add(account.AccountId))
                throw new InvalidOperationException($"Duplicate account id '{account.AccountId}'.");

            if (accountFilter is not null && !accountFilter.Contains(account.AccountId))
                continue;
            if (filter.AccountType is AccountType type && account.Type != type)
                continue;

            eligibleAccounts.Add(account);
        }

        eligibleAccounts.Sort(static (a, b) =>
        {
            var byCode = StringComparer.OrdinalIgnoreCase.Compare(a.Code, b.Code);
            if (byCode != 0) return byCode;

            var byName = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            if (byName != 0) return byName;

            return a.AccountId.CompareTo(b.AccountId);
        });

        var accountRows = new List<AccountBillOutstandingReportRow>();
        Int128 grandOpen = 0;
        Int128 grandOnAccount = 0;
        Int128 grandUnreconciled = 0;
        Int128 grandNotDue = 0;
        Int128 grand0To30 = 0;
        Int128 grand31To60 = 0;
        Int128 grand61To90 = 0;
        Int128 grandOver90 = 0;

        foreach (var account in eligibleAccounts)
        {
            var calc = BillOutstandingCalculator.CalculateForAccount(
                filter.AsOf,
                account.AccountId,
                bills,
                allocations,
                filter.IncludeSettled);

            // Unreconciled ledger movement is the difference between the
            // account's ledger closing balance and what bills/On Account
            // already account for. It is computed before bucket filtering so
            // a bucket view still ties out to the ledger via this unbucketed
            // line. Callers that do not supply ledger closings keep the old
            // allocations-only report unchanged.
            var unreconciled = ledgerClosings is not null
                ? checked((long)((Int128)ledgerClosings.GetValueOrDefault(account.AccountId) - calc.NetOutstandingMinor))
                : 0;

            var billRows = calc.Bills;
            var openTotal = calc.OpenBillsTotalMinor;
            var ageing = calc.Ageing;

            if (filter.Bucket is BillAgeingBucket bucket)
            {
                var filtered = billRows.Where(r => r.AgeingBucket == bucket).ToList();
                if (filtered.Count == 0 && unreconciled == 0 && !filter.IncludeSettled)
                    continue;

                Int128 filteredOpen = 0;
                foreach (var row in filtered)
                    filteredOpen += row.OpenBalanceMinor;

                billRows = filtered;
                openTotal = checked((long)filteredOpen);
                ageing = bucket switch
                {
                    BillAgeingBucket.NotDue => new BillAgeingTotals(openTotal, 0, 0, 0, 0),
                    BillAgeingBucket.Days0To30 => new BillAgeingTotals(0, openTotal, 0, 0, 0),
                    BillAgeingBucket.Days31To60 => new BillAgeingTotals(0, 0, openTotal, 0, 0),
                    BillAgeingBucket.Days61To90 => new BillAgeingTotals(0, 0, 0, openTotal, 0),
                    BillAgeingBucket.Over90Days => new BillAgeingTotals(0, 0, 0, 0, openTotal),
                    _ => throw new ArgumentOutOfRangeException(nameof(filter), bucket, "Unknown ageing bucket.")
                };
            }
            else if (billRows.Count == 0 && calc.OnAccountMinor == 0 && unreconciled == 0 && !filter.IncludeSettled)
            {
                continue;
            }

            var netOutstanding = checked((long)(
                (Int128)openTotal + calc.OnAccountMinor + unreconciled));

            accountRows.Add(new AccountBillOutstandingReportRow(
                account.AccountId,
                account.Code,
                account.Name,
                account.Type,
                billRows,
                openTotal,
                calc.OnAccountMinor,
                netOutstanding,
                ageing,
                unreconciled));

            grandOpen += openTotal;
            grandOnAccount += calc.OnAccountMinor;
            grandUnreconciled += unreconciled;
            grandNotDue += ageing.NotDueMinor;
            grand0To30 += ageing.Days0To30Minor;
            grand31To60 += ageing.Days31To60Minor;
            grand61To90 += ageing.Days61To90Minor;
            grandOver90 += ageing.Over90DaysMinor;
        }

        var grandAgeing = new BillAgeingTotals(
            checked((long)grandNotDue),
            checked((long)grand0To30),
            checked((long)grand31To60),
            checked((long)grand61To90),
            checked((long)grandOver90));

        return new BillOutstandingReport(
            filter.AsOf,
            accountRows,
            checked((long)grandOpen),
            checked((long)grandOnAccount),
            checked((long)(grandOpen + grandOnAccount + grandUnreconciled)),
            grandAgeing,
            checked((long)grandUnreconciled));
    }
}
