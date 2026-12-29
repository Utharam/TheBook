using System.Globalization;
using TheBook.Core;

namespace TheBook.Reports.Tests;

/// <summary>
/// Pure in-report find and sort: case-insensitive code/name filtering with
/// ancestor retention, stable sibling sorting, balance-sheet section and
/// synthetic earnings placement, flat ledger-wise ordering, and composition
/// with hide-zero and common-size shaping.
/// </summary>
public sealed class ReportTreeFilterTests
{
    private static readonly BookSettings Settings = new("Test Books", "USD", 2, 1, new DateOnly(2026, 1, 1));

    [Fact]
    public void Filter_matches_code_or_name_case_insensitively_and_keeps_ancestor_groups()
    {
        var rows = SampleTrialBalance();

        var byName = ReportTreeFilter.FilterAndSort(rows, "cAsH", ReportSortMode.Default);
        Assert.Equal(["1000", "1100"], byName.Select(row => row.Code));
        Assert.Equal([0, 1], byName.Select(row => row.Level));

        var byCode = ReportTreeFilter.FilterAndSort(rows, "1210", ReportSortMode.Default);
        Assert.Equal(["1000", "1200", "1210"], byCode.Select(row => row.Code));

        var groupOnly = ReportTreeFilter.FilterAndSort(rows, "receiv", ReportSortMode.Default);
        Assert.Equal(["1000", "1200"], groupOnly.Select(row => row.Code));

        var noMatch = ReportTreeFilter.FilterAndSort(rows, "zzz", ReportSortMode.Default);
        Assert.Empty(noMatch);

        var whitespace = ReportTreeFilter.FilterAndSort(rows, "   ", ReportSortMode.Default);
        Assert.Equal(rows, whitespace);
    }

    [Fact]
    public void Name_sort_orders_siblings_within_each_parent_stably_and_descending_reverses_it()
    {
        var rows = NameSortSample();

        var ascending = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.NameAscending);
        Assert.Equal(
            ["1000", "2000", "2100", "3000", "3200", "3100"],
            ascending.Select(row => row.Code));
        Assert.Equal([0, 0, 1, 0, 1, 1], ascending.Select(row => row.Level));

        var descending = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.NameDescending);
        Assert.Equal(
            ["3000", "3100", "3200", "2000", "2100", "1000"],
            descending.Select(row => row.Code));

        var filtered = ReportTreeFilter.FilterAndSort(rows, "a", ReportSortMode.Default);
        Assert.Equal(["3000", "3100", "3200", "1000"], filtered.Select(row => row.Code));
    }

    [Fact]
    public void Amount_sort_uses_absolute_closing_magnitude_and_preserves_ties()
    {
        var rows = new List<TrialBalanceRow>
        {
            Tb(Guid.NewGuid(), null, "1000", "Big debit", isGroup: false, level: 0, closing: -100000),
            Tb(Guid.NewGuid(), null, "1100", "Small", isGroup: false, level: 0, closing: 2000),
            Tb(Guid.NewGuid(), null, "1200", "Big credit", isGroup: false, level: 0, closing: 100000),
            Tb(Guid.NewGuid(), null, "1300", "Medium", isGroup: false, level: 0, closing: -50000),
        };

        var highLow = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.AmountHighLow);
        Assert.Equal(
            ["Big debit", "Big credit", "Medium", "Small"],
            highLow.Select(row => row.Name));

        var lowHigh = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.AmountLowHigh);
        Assert.Equal(
            ["Small", "Medium", "Big debit", "Big credit"],
            lowHigh.Select(row => row.Name));

        var original = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.Default);
        Assert.Equal(rows, original);
    }

    [Fact]
    public void Trial_balance_ledger_wise_sort_orders_flat_leaves_and_filter_respects_hide_zero()
    {
        var rows = new List<TrialBalanceRow>
        {
            Tb(Guid.NewGuid(), null, "1000", "Assets", isGroup: true, level: 0, closing: -9000),
            Tb(Guid.NewGuid(), null, "1100", "Cash", isGroup: false, level: 1, closing: -5000),
            Tb(Guid.NewGuid(), null, "1200", "Zero Alpha", isGroup: false, level: 1, closing: 0),
            Tb(Guid.NewGuid(), null, "1300", "Beta Bank", isGroup: false, level: 1, closing: 3000),
            Tb(Guid.NewGuid(), null, "1400", "Alpha Loan", isGroup: false, level: 1, closing: -7000),
        };

        var filtered = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(
                HideZeroRows: true,
                LedgerWise: true,
                FindQuery: "alpha"));
        var single = Assert.Single(filtered);
        Assert.Equal("Alpha Loan", single.Name);
        Assert.Equal(0, single.Level);
        Assert.False(single.IsGroup);

        var sorted = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(
                HideZeroRows: true,
                LedgerWise: true,
                SortMode: ReportSortMode.AmountHighLow));
        Assert.Equal(
            ["Alpha Loan", "Cash", "Beta Bank"],
            sorted.Select(row => row.Name));

        var byName = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(
                HideZeroRows: true,
                LedgerWise: true,
                SortMode: ReportSortMode.NameAscending));
        Assert.Equal(
            ["Alpha Loan", "Beta Bank", "Cash"],
            byName.Select(row => row.Name));
    }

    [Fact]
    public void Hide_zero_runs_before_find_so_hidden_rows_stay_hidden()
    {
        var rows = new List<TrialBalanceRow>
        {
            Tb(Guid.NewGuid(), null, "1000", "Assets", isGroup: true, level: 0, closing: -5000),
            Tb(Guid.NewGuid(), null, "1100", "Cash", isGroup: false, level: 1, closing: -5000),
            Tb(Guid.NewGuid(), null, "1200", "Idle", isGroup: false, level: 1, closing: 0),
        };

        var hidden = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(HideZeroRows: true, FindQuery: "idle"));
        Assert.Empty(hidden);

        var cash = ReportShaping.ShapeTrialBalanceRows(
            rows,
            new TrialBalanceDisplayOptions(HideZeroRows: true, FindQuery: "cash"));
        Assert.Equal(["1000", "1100"], cash.Select(row => row.Code));
        Assert.Equal(-5000, cash[0].ClosingMinor);
        Assert.Equal(-5000, cash[1].ClosingMinor);
    }

    [Fact]
    public void Profit_and_loss_filter_keeps_ancestors_and_common_size_uses_full_revenue()
    {
        var revenueId = Guid.NewGuid();
        var rows = new List<ProfitAndLossRow>
        {
            Pl(revenueId, null, "4000", "Revenue", AccountType.Revenue, isGroup: true, level: 0, amount: 80000),
            Pl(Guid.NewGuid(), revenueId, "4100", "Sales", AccountType.Revenue, isGroup: false, level: 1, amount: 100000),
            Pl(Guid.NewGuid(), revenueId, "4200", "Discounts", AccountType.Revenue, isGroup: false, level: 1, amount: -20000),
            Pl(Guid.NewGuid(), null, "5000", "Rent", AccountType.Expense, isGroup: false, level: 0, amount: 15000),
        };

        var tree = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            rows,
            Settings,
            [],
            CultureInfo.InvariantCulture,
            new ProfitAndLossDisplayOptions(
                ShowCommonSize: true,
                FindQuery: "sales",
                SortMode: ReportSortMode.AmountHighLow),
            revenueMinor: 100000);

        var revenue = Assert.Single(tree.Roots);
        Assert.Equal(["4000 Revenue", "800.00", "80.0%"], revenue.Cells);
        var sales = Assert.Single(revenue.Children!);
        Assert.Equal("4100 Sales", sales.Cells[0]);
        Assert.Equal("1,000.00", sales.Cells[1]);
        Assert.Equal("100.0%", sales.Cells[2]);
        Assert.Equal(2, tree.AccountIds.Count);
    }

    [Fact]
    public void Balance_sheet_sort_preserves_section_order_and_keeps_synthetic_earnings_last()
    {
        var rows = SampleBalanceSheet();

        var highLow = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.AmountHighLow);
        Assert.Equal(
            ["Assets", "Cash", "Bank", "Liabilities", "Payable", "Accrued", "Equity", "Capital", "Drawings", "Retained earnings (prior years)", "Current year earnings"],
            highLow.Select(row => row.Name));

        var ascending = ReportTreeFilter.FilterAndSort(rows, "", ReportSortMode.NameAscending);
        Assert.Equal(
            ["Assets", "Bank", "Cash", "Liabilities", "Accrued", "Payable", "Equity", "Capital", "Drawings", "Retained earnings (prior years)", "Current year earnings"],
            ascending.Select(row => row.Name));
        Assert.Equal(
            [BalanceSheetSection.Assets, BalanceSheetSection.Assets, BalanceSheetSection.Assets, BalanceSheetSection.Liabilities, BalanceSheetSection.Liabilities, BalanceSheetSection.Liabilities, BalanceSheetSection.Equity, BalanceSheetSection.Equity, BalanceSheetSection.Equity, BalanceSheetSection.Equity, BalanceSheetSection.Equity],
            highLow.Select(row => row.Section));

        var filtered = ReportTreeFilter.FilterAndSort(rows, "cash", ReportSortMode.Default);
        Assert.Equal(["Assets", "Cash"], filtered.Select(row => row.Name));
    }

    [Fact]
    public void Balance_sheet_filter_keeps_synthetic_earnings_with_their_section()
    {
        var rows = SampleBalanceSheet();

        var filtered = ReportTreeFilter.FilterAndSort(rows, "current year", ReportSortMode.Default);
        Assert.Equal(["Equity", "Current year earnings"], filtered.Select(row => row.Name));
        Assert.All(filtered, row => Assert.Equal(BalanceSheetSection.Equity, row.Section));
        Assert.True(filtered[1].IsSynthetic);
    }

    [Fact]
    public void Tree_builders_keep_row_maps_and_expansion_valid_after_find_and_sort()
    {
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var bankId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            Tb(assetsId, null, "1000", "Assets", isGroup: true, level: 0, closing: -9000),
            Tb(cashId, assetsId, "1100", "Cash", isGroup: false, level: 1, closing: -5000),
            Tb(bankId, assetsId, "1200", "Bank", isGroup: false, level: 1, closing: -4000),
        };

        var tree = TrialBalanceTreeBuilder.Build(
            rows,
            Settings,
            [assetsId],
            CultureInfo.InvariantCulture,
            new TrialBalanceDisplayOptions(
                FindQuery: "a",
                SortMode: ReportSortMode.NameAscending));

        var assets = Assert.Single(tree.Roots);
        Assert.True(assets.IsExpanded);
        Assert.Equal(assetsId, tree.AccountIds[assets]);
        Assert.Equal(["1200 Bank", "1100 Cash"], assets.Children!.Select(child => child.Cells[0]));
        Assert.Equal(bankId, tree.AccountIds[assets.Children![0]]);
        Assert.Equal(cashId, tree.AccountIds[assets.Children![1]]);
    }

    private static List<TrialBalanceRow> SampleTrialBalance() =>
    [
        Tb(Guid.NewGuid(), null, "1000", "Assets", isGroup: true, level: 0, closing: -1000),
        Tb(Guid.NewGuid(), null, "1100", "Cash", isGroup: false, level: 1, closing: -1000),
        Tb(Guid.NewGuid(), null, "1200", "Receivables", isGroup: true, level: 1, closing: 2000),
        Tb(Guid.NewGuid(), null, "1210", "Customer A", isGroup: false, level: 2, closing: 2000),
        Tb(Guid.NewGuid(), null, "1300", "Bank", isGroup: false, level: 1, closing: 0),
        Tb(Guid.NewGuid(), null, "2000", "Expenses", isGroup: true, level: 0, closing: 1000),
        Tb(Guid.NewGuid(), null, "2100", "Rent", isGroup: false, level: 1, closing: 1000),
    ];

    private static List<TrialBalanceRow> NameSortSample() =>
    [
        Tb(Guid.NewGuid(), null, "3000", "Zulu group", isGroup: true, level: 0, closing: 0),
        Tb(Guid.NewGuid(), null, "3100", "Bravo", isGroup: false, level: 1, closing: 0),
        Tb(Guid.NewGuid(), null, "3200", "Alpha", isGroup: false, level: 1, closing: 0),
        Tb(Guid.NewGuid(), null, "1000", "Delta", isGroup: false, level: 0, closing: 0),
        Tb(Guid.NewGuid(), null, "2000", "Echo group", isGroup: true, level: 0, closing: 0),
        Tb(Guid.NewGuid(), null, "2100", "Foxtrot", isGroup: false, level: 1, closing: 0),
    ];

    private static List<BalanceSheetRow> SampleBalanceSheet()
    {
        var assetsId = Guid.NewGuid();
        var liabilityId = Guid.NewGuid();
        var equityId = Guid.NewGuid();
        return
        [
            Bs(BalanceSheetSection.Assets, assetsId, null, "", "Assets", AccountType.Asset, true, 0, 100000, true),
            Bs(BalanceSheetSection.Assets, Guid.NewGuid(), assetsId, "1100", "Cash", AccountType.Asset, false, 1, 60000, false),
            Bs(BalanceSheetSection.Assets, Guid.NewGuid(), assetsId, "1200", "Bank", AccountType.Asset, false, 1, 40000, false),
            Bs(BalanceSheetSection.Liabilities, liabilityId, null, "", "Liabilities", AccountType.Liability, true, 0, 25000, true),
            Bs(BalanceSheetSection.Liabilities, Guid.NewGuid(), liabilityId, "2000", "Payable", AccountType.Liability, false, 1, 20000, false),
            Bs(BalanceSheetSection.Liabilities, Guid.NewGuid(), liabilityId, "2100", "Accrued", AccountType.Liability, false, 1, 5000, false),
            Bs(BalanceSheetSection.Equity, equityId, null, "", "Equity", AccountType.Equity, true, 0, 75000, true),
            Bs(BalanceSheetSection.Equity, Guid.NewGuid(), equityId, "3000", "Capital", AccountType.Equity, false, 1, 30000, false),
            Bs(BalanceSheetSection.Equity, Guid.NewGuid(), equityId, "3100", "Drawings", AccountType.Equity, false, 1, 5000, false),
            Bs(BalanceSheetSection.Equity, Guid.NewGuid(), null, "", "Retained earnings (prior years)", AccountType.Equity, false, 1, 20000, true),
            Bs(BalanceSheetSection.Equity, Guid.NewGuid(), null, "", "Current year earnings", AccountType.Equity, false, 1, 55000, true),
        ];
    }

    private static TrialBalanceRow Tb(
        Guid id,
        Guid? parentId,
        string code,
        string name,
        bool isGroup,
        int level,
        long closing) =>
        new(id, parentId, code, name, AccountType.Asset, isGroup, level, 0, 0, 0, closing);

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
