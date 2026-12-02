using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Builds a profit-and-loss view over the trial balance: revenue and expense rows keep
/// their chart hierarchy, every amount is natural positive, and totals use leaves only.
/// </summary>
public sealed class ProfitAndLossService
{
    public async Task<ProfitAndLossReport> BuildAsync(
        BookSession session,
        DateOnly start,
        DateOnly end,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var trialBalance = await new TrialBalanceService().BuildAsync(session, start, end, ct);
        var rows = new List<ProfitAndLossRow>();
        long revenue = 0;
        long expenses = 0;

        foreach (var row in trialBalance.Rows)
        {
            if (row.Type is not (AccountType.Revenue or AccountType.Expense))
            {
                continue;
            }

            var amount = row.Type == AccountType.Revenue
                ? row.CreditMinor - row.DebitMinor
                : row.DebitMinor - row.CreditMinor;

            rows.Add(new ProfitAndLossRow(
                row.AccountId,
                row.ParentId,
                row.Code,
                row.Name,
                row.Type,
                row.IsGroup,
                row.Level,
                amount));

            if (row.IsGroup)
            {
                continue;
            }

            if (row.Type == AccountType.Revenue)
            {
                revenue += amount;
            }
            else
            {
                expenses += amount;
            }
        }

        return new ProfitAndLossReport(
            rows,
            new ProfitAndLossTotals(revenue, expenses, revenue - expenses));
    }
}
