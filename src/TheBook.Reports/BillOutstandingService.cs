using TheBook.Core.Bills;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Database-backed bill-by-bill outstanding and ageing report entry point.
/// Loads accounts, bills, and posted bill allocations on or before the as-of
/// date, then delegates all shaping and totals to the pure
/// <see cref="BillOutstandingReportBuilder"/>. Open balances are derived from
/// posted allocations only, so historical as-of reports are exact and tie out
/// to the ledger closing balance for every bill-wise account.
/// </summary>
public sealed class BillOutstandingService
{
    /// <summary>
    /// Builds the bill outstanding report as of <paramref name="asOf"/>. The
    /// explicit <paramref name="asOf"/> is authoritative and overrides any
    /// <see cref="BillOutstandingFilter.AsOf"/> on the supplied filter.
    /// Allocations dated after <paramref name="asOf"/> are excluded.
    /// </summary>
    public async Task<BillOutstandingReport> BuildAsync(
        BookSession session,
        DateOnly asOf,
        BillOutstandingFilter? filter = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var effectiveFilter = filter is null
            ? new BillOutstandingFilter(asOf)
            : filter with { AsOf = asOf };

        var accountRecords = (await new AccountRepository(session).GetAllAsync(
                cancellationToken: ct))
            .ToList();
        var accounts = accountRecords
            .Select(account => new BillAccountInfo(
                account.Id,
                account.Code,
                account.Name,
                account.Type))
            .ToList();

        var billRepository = new BillRepository(session);
        var bills = (await billRepository.GetBillsAsync(
                accountId: null,
                includeSettled: true,
                asOf: asOf,
                ct: ct))
            .Select(bill => new BillInfo(
                bill.Id,
                bill.AccountId,
                bill.BillNumber,
                bill.BillDate,
                bill.DueDate,
                bill.OriginalAmountMinor))
            .ToList();

        var allocations = await billRepository.GetAllocationEntriesAsync(
            accountId: null,
            asOf: asOf,
            ct: ct);

        // Ledger tie-out applies only to accounts with bill-by-bill activity or
        // the bill-wise flag; ordinary ledger accounts are not part of this report.
        var billActivityAccounts = bills.Select(bill => bill.AccountId)
            .Concat(allocations.Select(allocation => allocation.AccountId))
            .ToHashSet();
        var relevantAccountIds = accountRecords
            .Where(account => account.IsBillWise || billActivityAccounts.Contains(account.Id))
            .Select(account => account.Id)
            .ToHashSet();
        var ledgerClosings = (await billRepository.GetLedgerClosingsAsync(
                asOf, ct: ct))
            .Where(pair => relevantAccountIds.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        return BillOutstandingReportBuilder.Build(
            accounts,
            bills,
            allocations,
            effectiveFilter,
            ledgerClosings);
    }
}
