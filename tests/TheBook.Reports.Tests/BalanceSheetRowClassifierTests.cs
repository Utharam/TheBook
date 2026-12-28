using TheBook.Core;

namespace TheBook.Reports.Tests;

/// <summary>
/// Balance-sheet drill-down must route real accounts to the ledger, route
/// synthetic current-year earnings to profit and loss, and ignore the prior-year
/// synthetic row instead of opening a bogus ledger.
/// </summary>
public sealed class BalanceSheetRowClassifierTests
{
    private static BalanceSheetRow Row(string name, bool isGroup, bool isSynthetic) =>
        new(
            BalanceSheetSection.Equity,
            Guid.NewGuid(),
            null,
            string.Empty,
            name,
            AccountType.Equity,
            isGroup,
            isGroup ? 0 : 1,
            100,
            isSynthetic);

    [Fact]
    public void Real_leaf_accounts_open_the_ledger()
    {
        var row = Row("Capital", isGroup: false, isSynthetic: false);

        Assert.Equal(BalanceSheetRowAction.OpenLedger, BalanceSheetRowClassifier.Classify(row));
    }

    [Fact]
    public void Real_group_accounts_do_not_open_the_ledger()
    {
        var row = Row("Equity", isGroup: true, isSynthetic: false);

        Assert.Equal(BalanceSheetRowAction.None, BalanceSheetRowClassifier.Classify(row));
    }

    [Fact]
    public void Section_headings_do_not_open_the_ledger()
    {
        var row = Row("Assets", isGroup: true, isSynthetic: true);

        Assert.Equal(BalanceSheetRowAction.None, BalanceSheetRowClassifier.Classify(row));
    }

    [Fact]
    public void Prior_years_retained_earnings_does_not_navigate()
    {
        var row = Row(
            BalanceSheetRowClassifier.RetainedEarningsPriorYearsName,
            isGroup: false,
            isSynthetic: true);

        Assert.Equal(BalanceSheetRowAction.None, BalanceSheetRowClassifier.Classify(row));
    }

    [Fact]
    public void Current_year_earnings_routes_to_profit_and_loss()
    {
        var row = Row(
            BalanceSheetRowClassifier.CurrentYearEarningsName,
            isGroup: false,
            isSynthetic: true);

        Assert.Equal(BalanceSheetRowAction.OpenProfitAndLoss, BalanceSheetRowClassifier.Classify(row));
    }

    [Fact]
    public void Unknown_synthetic_leaves_do_not_open_the_ledger()
    {
        var row = Row("Synthetic adjustment", isGroup: false, isSynthetic: true);

        Assert.Equal(BalanceSheetRowAction.None, BalanceSheetRowClassifier.Classify(row));
    }
}
