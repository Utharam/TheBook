using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports;

/// <summary>
/// Builds an as-of balance sheet from the trial balance plus synthetic retained-earnings
/// rows. Prior earnings cover everything before the current fiscal year; current earnings
/// cover the fiscal year through the as-of date. Synthetic rows are display only.
/// </summary>
public sealed class BalanceSheetService
{
    private static readonly Guid AssetsSectionId = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid LiabilitiesSectionId = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid EquitySectionId = new("00000000-0000-0000-0000-000000000003");
    private static readonly Guid PriorEarningsId = new("00000000-0000-0000-0000-000000000004");
    private static readonly Guid CurrentEarningsId = new("00000000-0000-0000-0000-000000000005");

    public async Task<BalanceSheetReport> BuildAsync(
        BookSession session,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var trialBalance = await new TrialBalanceService().BuildAsync(
            session,
            DateOnly.MinValue,
            asOf,
            ct);

        var assets = BuildAccountRows(
            BalanceSheetSection.Assets,
            AccountType.Asset,
            trialBalance.Rows,
            closing => -closing);
        var liabilities = BuildAccountRows(
            BalanceSheetSection.Liabilities,
            AccountType.Liability,
            trialBalance.Rows,
            closing => closing);
        var equity = BuildAccountRows(
            BalanceSheetSection.Equity,
            AccountType.Equity,
            trialBalance.Rows,
            closing => closing);

        var fiscalYearStartMonth = session.Settings.FiscalYearStartMonth;
        var fiscalYearStart = FiscalYear.Label(asOf, fiscalYearStartMonth) < 1
            ? DateOnly.MinValue
            : FiscalYear.Range(asOf, fiscalYearStartMonth).Start;

        var currentEarnings = await new ProfitAndLossService().BuildAsync(
            session,
            fiscalYearStart,
            asOf,
            ct);

        long priorEarningsValue = 0;
        if (fiscalYearStart > DateOnly.MinValue)
        {
            var priorEnd = fiscalYearStart.AddDays(-1);
            var priorEarnings = await new ProfitAndLossService().BuildAsync(
                session,
                DateOnly.MinValue,
                priorEnd,
                ct);
            priorEarningsValue = priorEarnings.Totals.NetProfitMinor;
        }

        equity.Add(new BalanceSheetRow(
            BalanceSheetSection.Equity,
            PriorEarningsId,
            null,
            string.Empty,
            BalanceSheetRowClassifier.RetainedEarningsPriorYearsName,
            AccountType.Equity,
            false,
            1,
            priorEarningsValue,
            true));
        equity.Add(new BalanceSheetRow(
            BalanceSheetSection.Equity,
            CurrentEarningsId,
            null,
            string.Empty,
            BalanceSheetRowClassifier.CurrentYearEarningsName,
            AccountType.Equity,
            false,
            1,
            currentEarnings.Totals.NetProfitMinor,
            true));

        var assetTotal = LeafTotal(assets);
        var liabilityTotal = LeafTotal(liabilities);
        var equityTotal = LeafTotal(equity);

        var rows = new List<BalanceSheetRow>(
            assets.Count + liabilities.Count + equity.Count + 3)
        {
            SectionRow(BalanceSheetSection.Assets, AssetsSectionId, "Assets", AccountType.Asset, assetTotal),
        };
        rows.AddRange(assets);
        rows.Add(SectionRow(
            BalanceSheetSection.Liabilities,
            LiabilitiesSectionId,
            "Liabilities",
            AccountType.Liability,
            liabilityTotal));
        rows.AddRange(liabilities);
        rows.Add(SectionRow(
            BalanceSheetSection.Equity,
            EquitySectionId,
            "Equity",
            AccountType.Equity,
            equityTotal));
        rows.AddRange(equity);

        return new BalanceSheetReport(
            rows,
            new BalanceSheetTotals(
                assetTotal,
                liabilityTotal,
                equityTotal,
                assetTotal == liabilityTotal + equityTotal));
    }

    private static List<BalanceSheetRow> BuildAccountRows(
        BalanceSheetSection section,
        AccountType type,
        IReadOnlyList<TrialBalanceRow> trialRows,
        Func<long, long> naturalAmount)
    {
        var rows = new List<BalanceSheetRow>();
        foreach (var row in trialRows)
        {
            if (row.Type != type)
            {
                continue;
            }

            rows.Add(new BalanceSheetRow(
                section,
                row.AccountId,
                row.ParentId,
                row.Code,
                row.Name,
                row.Type,
                row.IsGroup,
                row.Level + 1,
                naturalAmount(row.ClosingMinor),
                false));
        }

        return rows;
    }

    private static long LeafTotal(IReadOnlyList<BalanceSheetRow> rows)
    {
        long total = 0;
        foreach (var row in rows)
        {
            if (!row.IsGroup)
            {
                total += row.AmountMinor;
            }
        }

        return total;
    }

    private static BalanceSheetRow SectionRow(
        BalanceSheetSection section,
        Guid id,
        string name,
        AccountType type,
        long amount) =>
        new(section, id, null, string.Empty, name, type, true, 0, amount, true);
}
