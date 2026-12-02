using System.Globalization;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Builds a trial balance from posted voucher lines. Opening is the signed sum of lines dated
/// before the period; period debit/credit are positive magnitudes; closing is opening plus the
/// period net. Group rows roll up their descendant leaves by signed balance.
/// </summary>
public sealed class TrialBalanceService
{
    public async Task<TrialBalanceReport> BuildAsync(
        BookSession session,
        DateOnly start,
        DateOnly end,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: ct);
        var balances = await LoadBalancesAsync(session, start, end, ct);
        var totals = new TotalsBuilder();
        var rows = new List<TrialBalanceRow>();

        foreach (var root in CoatTree.Build(accounts))
            rows.AddRange(BuildNode(root, level: 0, balances, totals).Rows);

        return new TrialBalanceReport(rows, totals.Build());
    }

    private static NodeResult BuildNode(
        AccountNode node,
        int level,
        IReadOnlyDictionary<Guid, AccountBalance> balances,
        TotalsBuilder totals)
    {
        var account = node.Account;
        var own = balances.GetValueOrDefault(account.Id, AccountBalance.Zero);
        totals.Add(own);

        long opening = own.Opening;
        long debit = own.Debit;
        long credit = own.Credit;
        var anyChildIncluded = false;
        var descendantRows = new List<TrialBalanceRow>();

        foreach (var child in node.Children)
        {
            var childResult = BuildNode(child, level + 1, balances, totals);
            opening += childResult.Opening;
            debit += childResult.Debit;
            credit += childResult.Credit;
            anyChildIncluded |= childResult.Included;
            descendantRows.AddRange(childResult.Rows);
        }

        var closing = opening + credit - debit;
        var nonZero = opening != 0 || debit != 0 || credit != 0 || closing != 0;
        var included = account.IsActive || nonZero || anyChildIncluded;

        IReadOnlyList<TrialBalanceRow> rows = descendantRows;
        if (included)
        {
            var subtreeRows = new List<TrialBalanceRow>(descendantRows.Count + 1)
            {
                new(
                    account.Id,
                    account.ParentId,
                    account.Code,
                    account.Name,
                    account.Type,
                    account.IsGroup,
                    level,
                    opening,
                    debit,
                    credit,
                    closing),
            };
            subtreeRows.AddRange(descendantRows);
            rows = subtreeRows;
        }

        return new NodeResult(opening, debit, credit, included, rows);
    }

    private static async Task<IReadOnlyDictionary<Guid, AccountBalance>> LoadBalancesAsync(
        BookSession session,
        DateOnly start,
        DateOnly end,
        CancellationToken ct)
    {
        await using var command = session.Connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                l.account_id,
                CAST(COALESCE(SUM(CASE WHEN v.date < @start THEN l.amount_minor ELSE 0 END), 0) AS INTEGER),
                CAST(COALESCE(SUM(CASE WHEN v.date >= @start AND v.date <= @end
                                  AND l.amount_minor < 0 THEN -l.amount_minor ELSE 0 END), 0) AS INTEGER),
                CAST(COALESCE(SUM(CASE WHEN v.date >= @start AND v.date <= @end
                                  AND l.amount_minor > 0 THEN l.amount_minor ELSE 0 END), 0) AS INTEGER)
            FROM voucher_lines l
            JOIN vouchers v ON v.id = l.voucher_id
            GROUP BY l.account_id;
            """;
        command.Parameters.AddWithValue("@start", Date(start));
        command.Parameters.AddWithValue("@end", Date(end));

        // Read explicitly rather than through Dapper: SQLite reports untyped aggregate
        // columns as BLOBs when the GROUP BY produces no rows, which an empty ledger does.
        await using var reader = await command.ExecuteReaderAsync(ct);
        var balances = new Dictionary<Guid, AccountBalance>();
        while (await reader.ReadAsync(ct))
        {
            balances[Guid.ParseExact(reader.GetString(0), "N")] = new AccountBalance(
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetInt64(3));
        }

        return balances;
    }

    private static string Date(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private readonly record struct AccountBalance(long Opening, long Debit, long Credit)
    {
        public static AccountBalance Zero => new(0, 0, 0);

        public long Closing => Opening + Credit - Debit;
    }

    private sealed record NodeResult(
        long Opening,
        long Debit,
        long Credit,
        bool Included,
        IReadOnlyList<TrialBalanceRow> Rows);

    private sealed class TotalsBuilder
    {
        private long _openingDebit;
        private long _openingCredit;
        private long _debit;
        private long _credit;
        private long _closingDebit;
        private long _closingCredit;

        public void Add(AccountBalance balance)
        {
            AddSide(balance.Opening, ref _openingDebit, ref _openingCredit);
            _debit += balance.Debit;
            _credit += balance.Credit;
            AddSide(balance.Closing, ref _closingDebit, ref _closingCredit);
        }

        public TrialBalanceTotals Build() => new(
            _openingDebit,
            _openingCredit,
            _debit,
            _credit,
            _closingDebit,
            _closingCredit,
            _openingDebit == _openingCredit && _debit == _credit && _closingDebit == _closingCredit);

        private static void AddSide(long signed, ref long debit, ref long credit)
        {
            if (signed < 0)
                debit += -signed;
            else
                credit += signed;
        }
    }
}
