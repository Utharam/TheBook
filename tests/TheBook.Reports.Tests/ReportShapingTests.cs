using System.Globalization;
using TheBook.Core;

namespace TheBook.Reports.Tests;

/// <summary>
/// Pure F12 report shaping: zero-row pruning, trial-balance net and column
/// shaping, ledger-wise flat ordering, and common-size percentages.
/// </summary>
public sealed class ReportShapingTests
{
    private static readonly BookSettings Settings = new("Test Books", "USD", 2, 1, new DateOnly(2026, 1, 1));

    [Fact]
    public void Trial_balance_hides_zero_rows_and_prunes_groups_without_visible_descendants()
    {
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var idleId = Guid.NewGuid();
        var liabilitiesId = Guid.NewGuid();
        var emptyPayableId = Guid.NewGuid();
        var dormantId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            Tb(assetsId, null, "1000", "Assets", isGroup: true, level: 0, opening: -10000, debit: 1000, credit: 0, closing: -9000),
            Tb(cashId, assetsId, "1100", "Cash", isGroup: false, level: 1, opening: -10000, debit: 1000, credit: 0, closing: -9000),
            Tb(idleId, assetsId, "1200", "Idle", isGroup: false, level: 1, opening: 0, debit: 0, credit: 0, closing: 0),
            Tb(liabilitiesId, null, "2000", "Liabilities", isGroup: true, level: 0, opening: 0, debit: 0, credit: 0, closing: 0),
            Tb(emptyPayableId, liabilitiesId, "2100", "Payable", isGroup: false, level: 1, opening: 0, debit: 0, credit: 0, closing: 0),
            Tb(dormantId, null, "3000", "Dormant", isGroup: false, level: 0, opening: 0, debit: 0, credit: 0, closing: 0),
        };

        var shaped = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(HideZeroRows: true));

        Assert.Equal(["1000", "1100"], shaped.Select(row => row.Code));
        Assert.Equal(rows[0], shaped[0]);
        Assert.Equal(rows[1], shaped[1]);
    }

    [Fact]
    public void Trial_balance_keeps_a_zero_net_group_that_has_visible_descendants()
    {
        var groupId = Guid.NewGuid();
        var debitId = Guid.NewGuid();
        var creditId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            Tb(groupId, null, "1000", "Assets", isGroup: true, level: 0, opening: 0, debit: 5000, credit: 5000, closing: 0),
            Tb(debitId, groupId, "1100", "Debit child", isGroup: false, level: 1, opening: 0, debit: 5000, credit: 0, closing: -5000),
            Tb(creditId, groupId, "1200", "Credit child", isGroup: false, level: 1, opening: 0, debit: 0, credit: 5000, closing: 5000),
        };

        var shaped = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(HideZeroRows: true));

        Assert.Equal(["1000", "1100", "1200"], shaped.Select(row => row.Code));
    }

    [Fact]
    public void Trial_balance_keeps_rows_with_any_non_zero_value()
    {
        var activityOnly = Tb(
            Guid.NewGuid(), null, "1100", "Activity only", isGroup: false, level: 0,
            opening: 0, debit: 0, credit: 0, closing: 7500);
        var zero = Tb(
            Guid.NewGuid(), null, "1200", "Zero", isGroup: false, level: 0,
            opening: 0, debit: 0, credit: 0, closing: 0);

        var shaped = ReportShaping.ShapeTrialBalanceRows(
            [activityOnly, zero],
            new TrialBalanceDisplayOptions(HideZeroRows: true));

        var kept = Assert.Single(shaped);
        Assert.Equal("1100", kept.Code);
        Assert.Equal(7500, kept.ClosingMinor);
    }

    [Fact]
    public void Ledger_wise_keeps_only_posting_rows_sorted_by_code_then_name()
    {
        var parentId = Guid.NewGuid();
        var betaId = Guid.NewGuid();
        var alphaId = Guid.NewGuid();
        var zetaId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            Tb(parentId, null, "1000", "Assets", isGroup: true, level: 0, opening: -10000, debit: 0, credit: 0, closing: -10000),
            Tb(zetaId, parentId, "2000", "Zeta", isGroup: false, level: 1, opening: -4000, debit: 1000, credit: 0, closing: -3000),
            Tb(betaId, parentId, "1000", "Beta", isGroup: false, level: 1, opening: -3000, debit: 0, credit: 500, closing: -3500),
            Tb(alphaId, parentId, "1000", "Alpha", isGroup: false, level: 1, opening: -3000, debit: 0, credit: 500, closing: -3500),
            Tb(cashId, parentId, "1000", "Alpha", isGroup: false, level: 1, opening: 0, debit: 0, credit: 0, closing: 0),
        };

        var shaped = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(LedgerWise: true));

        // AccountId breaks the tie between two identical code/name rows deterministically.
        var expectedIds = new[] { alphaId, cashId }.OrderBy(id => id).ToArray();
        Assert.Equal(4, shaped.Count);
        Assert.DoesNotContain(shaped, row => row.IsGroup);
        Assert.Equal(["Alpha", "Alpha", "Beta", "Zeta"], shaped.Select(row => row.Name));
        Assert.Equal(expectedIds, shaped.Where(row => row.Code == "1000" && row.Name == "Alpha").Select(row => row.AccountId));
        Assert.All(shaped, row => Assert.Equal(0, row.Level));
        Assert.Equal(rows[1].OpeningMinor, shaped.Single(row => row.AccountId == zetaId).OpeningMinor);
        Assert.Equal(rows[1].DebitMinor, shaped.Single(row => row.AccountId == zetaId).DebitMinor);
        Assert.Equal(rows[1].CreditMinor, shaped.Single(row => row.AccountId == zetaId).CreditMinor);
        Assert.Equal(rows[1].ClosingMinor, shaped.Single(row => row.AccountId == zetaId).ClosingMinor);
    }

    [Fact]
    public void Ledger_wise_can_hide_zero_rows_and_orders_by_code_before_name()
    {
        var rows = new List<TrialBalanceRow>
        {
            Tb(Guid.NewGuid(), null, "4000", "Sales", isGroup: false, level: 0, opening: 0, debit: 0, credit: 1000, closing: 1000),
            Tb(Guid.NewGuid(), null, "1000", "Zero", isGroup: false, level: 0, opening: 0, debit: 0, credit: 0, closing: 0),
            Tb(Guid.NewGuid(), null, "1000", "Cash", isGroup: false, level: 0, opening: -1000, debit: 0, credit: 0, closing: -1000),
        };

        var shaped = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(HideZeroRows: true, LedgerWise: true));

        Assert.Equal(["Cash", "Sales"], shaped.Select(row => row.Name));
    }

    [Fact]
    public void Net_minor_is_debit_minus_credit()
    {
        Assert.Equal(6000, ReportShaping.NetMinor(Tb(Guid.NewGuid(), null, "1", "Debit", false, 0, 0, 10000, 4000, 0)));
        Assert.Equal(-6000, ReportShaping.NetMinor(Tb(Guid.NewGuid(), null, "2", "Credit", false, 0, 0, 4000, 10000, 0)));
        Assert.Equal(0, ReportShaping.NetMinor(Tb(Guid.NewGuid(), null, "3", "Flat", false, 0, 0, 500, 500, 0)));
    }

    [Fact]
    public void Trial_balance_tree_columns_follow_the_enabled_options_and_net_shows_dr_or_cr()
    {
        var rows = new List<TrialBalanceRow>
        {
            Tb(Guid.NewGuid(), null, "1000", "Cash", isGroup: false, level: 0, opening: -10000, debit: 6000, credit: 0, closing: -4000),
            Tb(Guid.NewGuid(), null, "2000", "Payable", isGroup: false, level: 0, opening: 0, debit: 0, credit: 10000, closing: 10000),
        };

        var netOnly = TrialBalanceTreeBuilder.Build(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new TrialBalanceDisplayOptions(
                ShowOpening: false,
                ShowPeriodDrCr: false,
                ShowNet: true,
                ShowClosing: true));

        Assert.Equal(["1000 Cash", "60.00 Dr", "40.00 Dr"], netOnly.Roots[0].Cells);
        Assert.Equal(["2000 Payable", "100.00 Cr", "100.00 Cr"], netOnly.Roots[1].Cells);

        var movementOnly = TrialBalanceTreeBuilder.Build(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new TrialBalanceDisplayOptions(
                ShowOpening: true,
                ShowPeriodDrCr: true,
                ShowNet: false,
                ShowClosing: false));

        Assert.Equal(["1000 Cash", "100.00 Dr", "60.00", "\u2014"], movementOnly.Roots[0].Cells);
    }

    [Fact]
    public void Trial_balance_tree_builder_applies_ledger_wise_and_zero_options()
    {
        var rows = new List<TrialBalanceRow>
        {
            Tb(Guid.NewGuid(), null, "2000", "Beta", isGroup: false, level: 0, opening: -1000, debit: 0, credit: 0, closing: -1000),
            Tb(Guid.NewGuid(), null, "1000", "Group", isGroup: true, level: 0, opening: -1000, debit: 0, credit: 0, closing: -1000),
            Tb(Guid.NewGuid(), null, "1100", "Alpha", isGroup: false, level: 1, opening: -1000, debit: 0, credit: 0, closing: -1000),
            Tb(Guid.NewGuid(), null, "1200", "Zero", isGroup: false, level: 1, opening: 0, debit: 0, credit: 0, closing: 0),
        };

        var tree = TrialBalanceTreeBuilder.Build(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new TrialBalanceDisplayOptions(HideZeroRows: true, LedgerWise: true));

        Assert.Equal(["1100 Alpha", "2000 Beta"], tree.Roots.Select(row => row.Cells[0]));
        Assert.All(tree.Roots, row => Assert.False(row.IsGroup));
        Assert.All(tree.Roots, row => Assert.Null(row.Children));
    }

    [Fact]
    public void Profit_and_loss_hides_zero_leaves_and_empty_groups_but_keeps_groups_with_visible_children()
    {
        var revenueGroupId = Guid.NewGuid();
        var emptyGroupId = Guid.NewGuid();
        var rows = new List<ProfitAndLossRow>
        {
            Pl(revenueGroupId, null, "4000", "Revenue", AccountType.Revenue, isGroup: true, level: 0, amount: 0),
            Pl(Guid.NewGuid(), revenueGroupId, "4100", "Sales", AccountType.Revenue, isGroup: false, level: 1, amount: 50000),
            Pl(Guid.NewGuid(), revenueGroupId, "4900", "Discounts", AccountType.Revenue, isGroup: false, level: 1, amount: -50000),
            Pl(emptyGroupId, null, "5000", "Empty expenses", AccountType.Expense, isGroup: true, level: 0, amount: 0),
            Pl(Guid.NewGuid(), emptyGroupId, "5100", "Idle", AccountType.Expense, isGroup: false, level: 1, amount: 0),
            Pl(Guid.NewGuid(), null, "5200", "Rent", AccountType.Expense, isGroup: false, level: 0, amount: 15000),
        };
        var report = new ProfitAndLossReport(rows, new ProfitAndLossTotals(50000, 15000, 35000));

        var shaped = ReportShaping.ShapeProfitAndLossRows(
            report.Rows,
            new ProfitAndLossDisplayOptions(HideZeroRows: true));

        Assert.Equal(["4000", "4100", "4900", "5200"], shaped.Select(row => row.Code));
        Assert.Equal(50000, report.Totals.RevenueMinor);
        Assert.Equal(15000, report.Totals.ExpensesMinor);
        Assert.Equal(35000, report.Totals.NetProfitMinor);
    }

    [Fact]
    public void Balance_sheet_hides_zero_rows_and_synthetic_zero_earnings_and_prunes_empty_sections()
    {
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var emptyLiabilitiesId = Guid.NewGuid();
        var payableId = Guid.NewGuid();
        var equityId = Guid.NewGuid();
        var capitalId = Guid.NewGuid();
        var priorEarningsId = Guid.NewGuid();
        var currentEarningsId = Guid.NewGuid();
        var rows = new List<BalanceSheetRow>
        {
            Bs(BalanceSheetSection.Assets, assetsId, null, string.Empty, "Assets", AccountType.Asset, isGroup: true, level: 0, amount: 10000, synthetic: true),
            Bs(BalanceSheetSection.Assets, cashId, assetsId, "1100", "Cash", AccountType.Asset, isGroup: false, level: 1, amount: 10000, synthetic: false),
            Bs(BalanceSheetSection.Liabilities, emptyLiabilitiesId, null, string.Empty, "Liabilities", AccountType.Liability, isGroup: true, level: 0, amount: 0, synthetic: true),
            Bs(BalanceSheetSection.Liabilities, payableId, emptyLiabilitiesId, "2000", "Payable", AccountType.Liability, isGroup: false, level: 1, amount: 0, synthetic: false),
            Bs(BalanceSheetSection.Equity, equityId, null, string.Empty, "Equity", AccountType.Equity, isGroup: true, level: 0, amount: 10500, synthetic: true),
            Bs(BalanceSheetSection.Equity, capitalId, equityId, "3000", "Capital", AccountType.Equity, isGroup: false, level: 1, amount: 10000, synthetic: false),
            Bs(BalanceSheetSection.Equity, priorEarningsId, equityId, string.Empty, "Retained earnings (prior years)", AccountType.Equity, isGroup: false, level: 1, amount: 0, synthetic: true),
            Bs(BalanceSheetSection.Equity, currentEarningsId, equityId, string.Empty, "Current year earnings", AccountType.Equity, isGroup: false, level: 1, amount: 500, synthetic: true),
        };
        var report = new BalanceSheetReport(rows, new BalanceSheetTotals(10000, 0, 10500, false));

        var shaped = ReportShaping.ShapeBalanceSheetRows(
            report.Rows,
            new BalanceSheetDisplayOptions(HideZeroRows: true));

        Assert.Equal(
            ["Assets", "Cash", "Equity", "Capital", "Current year earnings"],
            shaped.Select(row => row.Name));
        Assert.DoesNotContain(shaped, row => row.Section == BalanceSheetSection.Liabilities);
        Assert.DoesNotContain(shaped, row => row.Name == "Retained earnings (prior years)");
        Assert.Equal(10000, report.Totals.AssetsMinor);
        Assert.Equal(10500, report.Totals.EquityMinor);
    }

    [Fact]
    public void Balance_sheet_hide_zero_can_empty_the_tree_when_every_row_is_zero()
    {
        var rows = new List<BalanceSheetRow>
        {
            Bs(BalanceSheetSection.Assets, Guid.NewGuid(), null, string.Empty, "Assets", AccountType.Asset, isGroup: true, level: 0, amount: 0, synthetic: true),
            Bs(BalanceSheetSection.Assets, Guid.NewGuid(), null, "1100", "Cash", AccountType.Asset, isGroup: false, level: 1, amount: 0, synthetic: false),
        };

        var shaped = ReportShaping.ShapeBalanceSheetRows(
            rows,
            new BalanceSheetDisplayOptions(HideZeroRows: true));

        Assert.Empty(shaped);
    }

    [Fact]
    public void Common_size_percent_is_share_of_denominator_and_null_when_denominator_is_not_positive()
    {
        Assert.Equal(25.0m, ReportShaping.CommonSizePercent(2500, 10000));
        Assert.Equal(-25.0m, ReportShaping.CommonSizePercent(-2500, 10000));
        Assert.Null(ReportShaping.CommonSizePercent(2500, 0));
        Assert.Null(ReportShaping.CommonSizePercent(2500, -10000));
        Assert.Equal("25.0%", ReportShaping.FormatCommonSizePercent(25.0m, CultureInfo.InvariantCulture));
        Assert.Equal("\u2014", ReportShaping.FormatCommonSizePercent(null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Profit_and_loss_common_size_column_uses_revenue_and_dashes_when_revenue_is_not_positive()
    {
        var rows = new List<ProfitAndLossRow>
        {
            Pl(Guid.NewGuid(), null, "4000", "Revenue", AccountType.Revenue, isGroup: true, level: 0, amount: 80000),
            Pl(Guid.NewGuid(), null, "4100", "Sales", AccountType.Revenue, isGroup: false, level: 1, amount: 100000),
            Pl(Guid.NewGuid(), null, "4900", "Discounts", AccountType.Revenue, isGroup: false, level: 1, amount: -20000),
            Pl(Guid.NewGuid(), null, "5000", "Rent", AccountType.Expense, isGroup: false, level: 0, amount: 15000),
        };

        var tree = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new ProfitAndLossDisplayOptions(ShowCommonSize: true),
            revenueMinor: 100000);

        var revenue = Assert.Single(tree.Roots, row => row.Cells[0] == "4000 Revenue");
        Assert.Equal("80.0%", revenue.Cells[2]);
        Assert.Equal(["4100 Sales", "1,000.00", "100.0%"], revenue.Children![0].Cells);
        Assert.Equal("-20.0%", revenue.Children[1].Cells[2]);
        var rent = Assert.Single(tree.Roots, row => row.Cells[0] == "5000 Rent");
        Assert.Equal(["5000 Rent", "150.00", "15.0%"], rent.Cells);

        var noRevenue = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new ProfitAndLossDisplayOptions(ShowCommonSize: true),
            revenueMinor: 0);

        Assert.All(WithDescendants(noRevenue.Roots), row => Assert.Equal("\u2014", row.Cells[2]));
    }

    [Fact]
    public void Balance_sheet_common_size_column_uses_total_assets_and_dashes_when_assets_are_not_positive()
    {
        var assetsId = Guid.NewGuid();
        var rows = new List<BalanceSheetRow>
        {
            Bs(BalanceSheetSection.Assets, assetsId, null, string.Empty, "Assets", AccountType.Asset, isGroup: true, level: 0, amount: 150000, synthetic: true),
            Bs(BalanceSheetSection.Assets, Guid.NewGuid(), assetsId, "1100", "Cash", AccountType.Asset, isGroup: false, level: 1, amount: 150000, synthetic: false),
            Bs(BalanceSheetSection.Liabilities, Guid.NewGuid(), null, string.Empty, "Liabilities", AccountType.Liability, isGroup: true, level: 0, amount: 50000, synthetic: true),
            Bs(BalanceSheetSection.Liabilities, Guid.NewGuid(), null, "2000", "Payable", AccountType.Liability, isGroup: false, level: 1, amount: 50000, synthetic: false),
        };

        var tree = FinancialStatementTreeBuilder.BuildBalanceSheet(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new BalanceSheetDisplayOptions(ShowCommonSize: true),
            totalAssetsMinor: 200000);

        Assert.Equal(["Assets", "1,500.00", "75.0%"], tree.Roots[0].Cells);
        var payable = Assert.Single(WithDescendants(tree.Roots), row => row.Cells[0] == "2000 Payable");
        Assert.Equal(["2000 Payable", "500.00", "25.0%"], payable.Cells);

        var noAssets = FinancialStatementTreeBuilder.BuildBalanceSheet(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new BalanceSheetDisplayOptions(ShowCommonSize: true),
            totalAssetsMinor: 0);

        Assert.All(WithDescendants(noAssets.Roots), row => Assert.Equal("\u2014", row.Cells[2]));
    }

    [Fact]
    public void Financial_statement_tree_builder_hides_zero_rows_when_requested()
    {
        var rows = new List<ProfitAndLossRow>
        {
            Pl(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, isGroup: false, level: 0, amount: 10000),
            Pl(Guid.NewGuid(), null, "5000", "Idle", AccountType.Expense, isGroup: false, level: 0, amount: 0),
        };

        var tree = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new ProfitAndLossDisplayOptions(HideZeroRows: true),
            revenueMinor: 10000);

        var root = Assert.Single(tree.Roots);
        Assert.Equal("4000 Sales", root.Cells[0]);
        Assert.Equal(2, root.Cells.Count);
    }

    private static IEnumerable<TreeTableRow> WithDescendants(IEnumerable<TreeTableRow> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
            if (row.Children is { Count: > 0 } children)
            {
                foreach (var child in WithDescendants(children))
                {
                    yield return child;
                }
            }
        }
    }

    private static TrialBalanceRow Tb(
        Guid id,
        Guid? parentId,
        string code,
        string name,
        bool isGroup,
        int level,
        long opening,
        long debit,
        long credit,
        long closing) =>
        new(id, parentId, code, name, AccountType.Asset, isGroup, level, opening, debit, credit, closing);

    private static ProfitAndLossRow Pl(
        Guid id,
        Guid? parentId,
        string code,
        string name,
        AccountType type,
        bool isGroup,
        int level,
        long amount) =>
        new(id, parentId, code, name, type, isGroup, level, amount);

    private static BalanceSheetRow Bs(
        BalanceSheetSection section,
        Guid id,
        Guid? parentId,
        string code,
        string name,
        AccountType type,
        bool isGroup,
        int level,
        long amount,
        bool synthetic) =>
        new(section, id, parentId, code, name, type, isGroup, level, amount, synthetic);
}
