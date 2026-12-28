using TheBook.Core;

namespace TheBook.Reports;

/// <summary>What activating a balance-sheet row should do.</summary>
public enum BalanceSheetRowAction
{
    /// <summary>Nothing opens: section headings and non-routable synthetic rows.</summary>
    None,

    /// <summary>Open the ledger for the row's account.</summary>
    OpenLedger,

    /// <summary>Open the profit-and-loss report for the synthetic current-year earnings row.</summary>
    OpenProfitAndLoss,
}

/// <summary>
/// Pure drill-down classification for balance-sheet rows. Synthetic
/// retained-earnings rows have no ledger account, so they must never open a
/// bogus ledger page; current-year earnings route to profit and loss instead.
/// </summary>
public static class BalanceSheetRowClassifier
{
    public const string RetainedEarningsPriorYearsName = "Retained earnings (prior years)";

    public const string CurrentYearEarningsName = "Current year earnings";

    public static BalanceSheetRowAction Classify(BalanceSheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsSynthetic)
        {
            return !row.IsGroup && string.Equals(row.Name, CurrentYearEarningsName, StringComparison.Ordinal)
                ? BalanceSheetRowAction.OpenProfitAndLoss
                : BalanceSheetRowAction.None;
        }

        return row.IsGroup ? BalanceSheetRowAction.None : BalanceSheetRowAction.OpenLedger;
    }
}
