using System.Globalization;
using Dapper;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Database-backed cost-centre reporting entry point for the UI and export
/// layers. Loads cost categories and centres (including inactive historical
/// masters), all posted voucher lines in the requested period, and their
/// cost-centre allocations, then hands them to <see cref="CostCentreSummaryBuilder"/>.
/// The builder guarantees allocated + unallocated equals the period line total
/// for every category, so cost-centre reports tie out to the trial balance and
/// profit-and-loss. Cost centres never alter ledger totals.
/// </summary>
public sealed class CostCentreReportService
{
    /// <summary>
    /// Builds a cost-centre summary for posted vouchers dated between
    /// <paramref name="from"/> and <paramref name="to"/> inclusive. If
    /// <paramref name="filter"/> carries its own dates the effective period is
    /// the intersection; account, category, and zero-row filters are applied by
    /// <see cref="CostCentreSummaryBuilder"/>.
    /// </summary>
    public async Task<CostCentreSummary> BuildAsync(
        BookSession session,
        DateOnly from,
        DateOnly to,
        CostCentreSummaryFilter? filter = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (to < from)
        {
            throw new ArgumentException("The period end date cannot be before the start date.", nameof(to));
        }

        filter ??= new CostCentreSummaryFilter();
        var effectiveFrom = filter.From is { } filterFrom && filterFrom > from ? filterFrom : from;
        var effectiveTo = filter.To is { } filterTo && filterTo < to ? filterTo : to;
        var effectiveFilter = filter with { From = effectiveFrom, To = effectiveTo };

        var repository = new CostCentreRepository(session);
        var categories = await repository.GetCategoriesAsync(
            includeInactive: true, cancellationToken: ct);
        var centres = await repository.GetCentresAsync(
            includeInactive: true, cancellationToken: ct);

        if (effectiveTo < effectiveFrom)
        {
            return CostCentreSummaryBuilder.Build(categories, centres, [], [], effectiveFilter);
        }

        var fromText = effectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toText = effectiveTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var lineRows = await session.Connection.QueryAsync<LineQueryRow>(
            new CommandDefinition(
                """
                SELECT l.id AS line_id,
                       v.date AS date,
                       l.account_id AS account_id,
                       l.amount_minor AS amount_minor
                FROM voucher_lines l
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE v.date >= @from AND v.date <= @to
                ORDER BY v.date, v.created_at, v.number, l.sort_order, l.id;
                """,
                new { from = fromText, to = toText },
                cancellationToken: ct));

        var allocationRows = await session.Connection.QueryAsync<AllocationQueryRow>(
            new CommandDefinition(
                """
                SELECT a.voucher_line_id AS line_id,
                       v.date AS date,
                       l.account_id AS account_id,
                       a.cost_centre_id AS cost_centre_id,
                       a.amount_minor AS amount_minor
                FROM voucher_line_cost_allocations a
                INNER JOIN voucher_lines l ON l.id = a.voucher_line_id
                INNER JOIN vouchers v ON v.id = l.voucher_id
                WHERE v.date >= @from AND v.date <= @to
                ORDER BY v.date, a.voucher_line_id, a.sort_order, a.id;
                """,
                new { from = fromText, to = toText },
                cancellationToken: ct));

        var lines = lineRows
            .Select(row => new CostCentreLineItem(
                Guid.ParseExact(row.line_id, "N"),
                DateOnly.ParseExact(row.date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Guid.ParseExact(row.account_id, "N"),
                row.amount_minor))
            .ToList();

        var allocations = allocationRows
            .Select(row => new CostCentreAllocationEntry(
                Guid.ParseExact(row.line_id, "N"),
                DateOnly.ParseExact(row.date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Guid.ParseExact(row.account_id, "N"),
                Guid.ParseExact(row.cost_centre_id, "N"),
                row.amount_minor))
            .ToList();

        return CostCentreSummaryBuilder.Build(
            categories, centres, lines, allocations, effectiveFilter);
    }

    private sealed record LineQueryRow(
        string line_id,
        string date,
        string account_id,
        long amount_minor);

    private sealed record AllocationQueryRow(
        string line_id,
        string date,
        string account_id,
        string cost_centre_id,
        long amount_minor);
}
