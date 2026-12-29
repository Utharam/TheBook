using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;

namespace TheBook.Data;

public sealed class VoucherRepository(BookSession session)
{
    public async Task<Voucher?> GetAsync(Guid id, SqliteTransaction? tx = null)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<VoucherRow>(
            new CommandDefinition(
                """
                SELECT id, type, number, date, narration, reference, flow_run_id,
                       reversal_of_id, is_reversal, is_reversed
                FROM vouchers
                WHERE id = @id;
                """,
                new { id = Key(id) },
                tx));

        if (row is null)
        {
            return null;
        }

        var lines = await GetLinesAsync(id, tx);
        return row.ToVoucher(lines);
    }

    public async Task<IReadOnlyList<Voucher>> GetByFlowRunAsync(Guid flowRunId, SqliteTransaction? tx = null)
    {
        var rows = await session.Connection.QueryAsync<VoucherRow>(
            new CommandDefinition(
                """
                SELECT id, type, number, date, narration, reference, flow_run_id,
                       reversal_of_id, is_reversal, is_reversed
                FROM vouchers
                WHERE flow_run_id = @flowRunId
                ORDER BY created_at, number;
                """,
                new { flowRunId = NullKey(flowRunId) },
                tx));

        var vouchers = new List<Voucher>();
        foreach (var row in rows)
        {
            var id = Guid.ParseExact(row.id, "N");
            vouchers.Add(row.ToVoucher(await GetLinesAsync(id, tx)));
        }

        return vouchers;
    }

    /// <summary>The reversal created for a voucher, or null when it has none.</summary>
    public async Task<Voucher?> GetReversalOfAsync(Guid voucherId, SqliteTransaction? tx = null)
    {
        var id = await session.Connection.ExecuteScalarAsync<string?>(
            new CommandDefinition(
                "SELECT id FROM vouchers WHERE reversal_of_id = @id LIMIT 1;",
                new { id = Key(voucherId) },
                tx));

        return id is null ? null : await GetAsync(Guid.ParseExact(id, "N"), tx);
    }

    public async Task<IReadOnlyList<VoucherLine>> GetLinesAsync(Guid id, SqliteTransaction? tx = null)
    {
        var rows = await session.Connection.QueryAsync<LineRow>(
            new CommandDefinition(
                """
                SELECT id, voucher_id, account_id, amount_minor, memo, sort_order,
                       currency_code, fx_rate, fx_amount_minor, fx_scale
                FROM voucher_lines
                WHERE voucher_id = @id
                ORDER BY sort_order;
                """,
                new { id = Key(id) },
                tx));

        var allocations = (await session.Connection.QueryAsync<AllocationRow>(
            new CommandDefinition(
                """
                SELECT a.id, a.voucher_line_id, a.cost_centre_id, a.amount_minor, a.sort_order
                FROM voucher_line_cost_allocations a
                INNER JOIN voucher_lines l ON l.id = a.voucher_line_id
                WHERE l.voucher_id = @id
                ORDER BY a.voucher_line_id, a.sort_order, a.id;
                """,
                new { id = Key(id) },
                tx)))
            .GroupBy(a => a.voucher_line_id)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<VoucherLineCostAllocation>)group
                    .Select(a => new VoucherLineCostAllocation(
                        Guid.ParseExact(a.id, "N"),
                        Guid.ParseExact(a.cost_centre_id, "N"),
                        a.amount_minor,
                        (int)a.sort_order))
                    .ToList());

        return rows.Select(r => new VoucherLine(
            Guid.ParseExact(r.id, "N"),
            Guid.ParseExact(r.voucher_id, "N"),
            Guid.ParseExact(r.account_id, "N"),
            r.amount_minor,
            r.memo,
            (int)r.sort_order,
            r.currency_code,
            r.fx_rate,
            r.fx_amount_minor,
            r.fx_scale is null ? null : (int)r.fx_scale.Value,
            allocations.GetValueOrDefault(r.id))).ToList();
    }

    /// <summary>All voucher ids in reading order (date, number), used for previous/next navigation.</summary>
    public async Task<IReadOnlyList<Guid>> GetOrderedIdsAsync(CancellationToken cancellationToken = default)
    {
        var ids = await session.Connection.QueryAsync<string>(
            new CommandDefinition(
                """
                SELECT id
                FROM vouchers
                ORDER BY date, number, created_at, id;
                """,
                cancellationToken: cancellationToken));

        return ids.Select(id => Guid.ParseExact(id, "N")).ToList();
    }

    public async Task InsertAsync(Voucher voucher, SqliteTransaction? tx = null)
    {
        ArgumentNullException.ThrowIfNull(voucher);

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO vouchers (
                    id, type, number, date, narration, reference, flow_run_id,
                    reversal_of_id, is_reversal, is_reversed, created_at)
                VALUES (
                    @id, @type, @number, @date, @narration, @reference, @flowRunId,
                    @reversalOfId, @isReversal, @isReversed, @createdAt);
                """,
                new
                {
                    id = Key(voucher.Id),
                    type = voucher.Type.ToString(),
                    number = voucher.Number,
                    date = Date(voucher.Date),
                    narration = voucher.Narration,
                    reference = voucher.Reference,
                    flowRunId = NullKey(voucher.FlowRunId),
                    reversalOfId = NullKey(voucher.ReversalOfId),
                    isReversal = ToInt(voucher.IsReversal),
                    isReversed = ToInt(voucher.IsReversed),
                    createdAt = Timestamp(),
                },
                tx));

        if (affected == 0)
        {
            throw new InvalidOperationException($"The voucher {voucher.Id} could not be inserted.");
        }

        for (var i = 0; i < voucher.Lines.Count; i++)
        {
            var line = voucher.Lines[i];
            var isBaseCurrency = string.IsNullOrEmpty(line.CurrencyCode)
                || string.Equals(line.CurrencyCode, session.Settings.Currency, StringComparison.OrdinalIgnoreCase);
            await session.Connection.ExecuteAsync(
                new CommandDefinition(
                    """
                    INSERT INTO voucher_lines (
                        id, voucher_id, account_id, amount_minor, memo, sort_order,
                        currency_code, fx_rate, fx_amount_minor, fx_scale)
                    VALUES (
                        @id, @voucherId, @accountId, @amountMinor, @memo, @sortOrder,
                        @currencyCode, @fxRate, @fxAmountMinor, @fxScale);
                    """,
                    new
                    {
                        id = Key(line.Id),
                        voucherId = Key(voucher.Id),
                        accountId = Key(line.AccountId),
                        amountMinor = line.AmountMinor,
                        memo = line.Memo,
                        sortOrder = line.SortOrder,
                        currencyCode = isBaseCurrency ? session.Settings.Currency : line.CurrencyCode,
                        fxRate = isBaseCurrency ? null : line.FxRate,
                        fxAmountMinor = isBaseCurrency ? null : line.FxAmountMinor,
                        fxScale = isBaseCurrency ? null : line.FxScale,
                    },
                    tx));

            if (line.CostAllocations is { Count: > 0 } allocations)
            {
                foreach (var allocation in allocations)
                {
                    await session.Connection.ExecuteAsync(
                        new CommandDefinition(
                            """
                            INSERT INTO voucher_line_cost_allocations (
                                id, voucher_line_id, cost_centre_id, amount_minor, sort_order)
                            VALUES (
                                @id, @voucherLineId, @costCentreId, @amountMinor, @sortOrder);
                            """,
                            new
                            {
                                id = Key(allocation.Id),
                                voucherLineId = Key(line.Id),
                                costCentreId = Key(allocation.CostCentreId),
                                amountMinor = allocation.AmountMinor,
                                sortOrder = allocation.SortOrder,
                            },
                            tx));
                }
            }
        }
    }

    public async Task SetReversedAsync(Guid id, SqliteTransaction? tx = null)
    {
        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE vouchers SET is_reversed = 1 WHERE id = @id;",
                new { id = Key(id) },
                tx));

        if (affected == 0)
        {
            throw new KeyNotFoundException($"The voucher {id} does not exist.");
        }
    }

    private sealed record VoucherRow(
        string id,
        string type,
        string number,
        string date,
        string? narration,
        string? reference,
        string? flow_run_id,
        string? reversal_of_id,
        long is_reversal,
        long is_reversed)
    {
        public Voucher ToVoucher(IReadOnlyList<VoucherLine> lines) => new(
            Guid.ParseExact(id, "N"),
            Enum.Parse<VoucherType>(type),
            number,
            DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            narration,
            reference,
            flow_run_id is null ? null : Guid.ParseExact(flow_run_id, "N"),
            reversal_of_id is null ? null : Guid.ParseExact(reversal_of_id, "N"),
            is_reversal == 1,
            is_reversed == 1,
            lines);
    }

    private sealed record LineRow(
        string id,
        string voucher_id,
        string account_id,
        long amount_minor,
        string? memo,
        long sort_order,
        string? currency_code,
        string? fx_rate,
        long? fx_amount_minor,
        long? fx_scale);

    private sealed record AllocationRow(
        string id,
        string voucher_line_id,
        string cost_centre_id,
        long amount_minor,
        long sort_order);

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static string? NullKey(Guid? id) =>
        id?.ToString("N", CultureInfo.InvariantCulture);

    private static string Date(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static long ToInt(bool value) => value ? 1 : 0;

    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
}
