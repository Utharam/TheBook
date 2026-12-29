using System.Globalization;

namespace TheBook.Reports;

/// <summary>
/// Screen-level display options for the trial balance. Defaults preserve the
/// traditional grouped tree with every column visible and no zero filtering.
/// </summary>
public sealed record TrialBalanceDisplayOptions(
    bool HideZeroRows = false,
    bool ShowOpening = true,
    bool ShowPeriodDrCr = true,
    bool ShowNet = false,
    bool ShowClosing = true,
    bool LedgerWise = false,
    string FindQuery = "",
    ReportSortMode SortMode = ReportSortMode.Default)
{
    public static readonly TrialBalanceDisplayOptions Default = new();
}

/// <summary>Screen-level display options for the profit and loss.</summary>
public sealed record ProfitAndLossDisplayOptions(
    bool HideZeroRows = false,
    bool ShowCommonSize = false,
    string FindQuery = "",
    ReportSortMode SortMode = ReportSortMode.Default)
{
    public static readonly ProfitAndLossDisplayOptions Default = new();
}

/// <summary>Screen-level display options for the balance sheet.</summary>
public sealed record BalanceSheetDisplayOptions(
    bool HideZeroRows = false,
    bool ShowCommonSize = false,
    string FindQuery = "",
    ReportSortMode SortMode = ReportSortMode.Default)
{
    public static readonly BalanceSheetDisplayOptions Default = new();
}

/// <summary>
/// Pure report shaping shared by the report screens and tests: zero-row
/// filtering, trial-balance net movement and ledger-wise flat ordering, and
/// common-size percentage maths. Shaping never changes report totals.
/// </summary>
public static class ReportShaping
{
    /// <summary>
    /// Period net movement in signed minor units, debit-positive
    /// (<c>DebitMinor - CreditMinor</c>). Positive means a net debit; negative
    /// means a net credit.
    /// </summary>
    public static long NetMinor(TrialBalanceRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.DebitMinor - row.CreditMinor;
    }

    /// <summary>
    /// Common-size percentage of <paramref name="denominatorMinor"/> in
    /// percentage points (for example 30.0 means 30.0%). Returns null when the
    /// denominator is zero or negative so callers render a dash rather than a
    /// misleading percentage.
    /// </summary>
    public static decimal? CommonSizePercent(long amountMinor, long denominatorMinor) =>
        denominatorMinor <= 0
            ? null
            : (decimal)amountMinor * 100m / denominatorMinor;

    /// <summary>Formats a common-size percentage, or a dash when it is undefined.</summary>
    public static string FormatCommonSizePercent(decimal? percent, CultureInfo? culture = null) =>
        percent is { } value
            ? value.ToString("0.0", culture ?? CultureInfo.CurrentCulture) + "%"
            : "\u2014";

    /// <summary>
    /// Shapes trial-balance rows for display. Zero filtering hides every row
    /// whose opening, debit, credit, and closing values are all zero, and prunes
    /// groups with no visible descendants. Ledger-wise mode keeps only posting
    /// (non-group) rows, resets them to level zero, and orders them by code then
    /// name for a deterministic flat list. Find/sort then applies to the shaped
    /// rows, so hidden zeros stay hidden and ledger-wise stays flat. Row values
    /// and report totals are never altered.
    /// </summary>
    public static IReadOnlyList<TrialBalanceRow> ShapeTrialBalanceRows(
        IReadOnlyList<TrialBalanceRow> rows,
        TrialBalanceDisplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);

        IReadOnlyList<TrialBalanceRow> shaped;
        if (options.LedgerWise)
        {
            var leaves = rows
                .Where(row => !row.IsGroup)
                .Where(row => !options.HideZeroRows || !IsZero(row))
                .OrderBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Code, StringComparer.Ordinal)
                .ThenBy(row => row.Name, StringComparer.Ordinal)
                .ThenBy(row => row.AccountId)
                .Select(row => row with { Level = 0, IsGroup = false });

            shaped = leaves.ToList();
        }
        else if (!options.HideZeroRows)
        {
            shaped = rows;
        }
        else
        {
            shaped = FilterZeroRows(
                rows,
                row => row.Level,
                row => row.IsGroup,
                IsZero,
                row => $"Trial balance row '{row.Code} {row.Name}' skips a level.");
        }

        return ReportTreeFilter.FilterAndSort(shaped, options.FindQuery, options.SortMode);
    }

    /// <summary>
    /// Shapes profit-and-loss rows for display. Zero-value leaves are hidden
    /// and groups whose descendants are all hidden are pruned; a group with
    /// visible descendants stays even when its own total nets to zero.
    /// Find/sort then shapes the remaining tree without altering values or
    /// report totals.
    /// </summary>
    public static IReadOnlyList<ProfitAndLossRow> ShapeProfitAndLossRows(
        IReadOnlyList<ProfitAndLossRow> rows,
        ProfitAndLossDisplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);

        IReadOnlyList<ProfitAndLossRow> shaped = options.HideZeroRows
            ? FilterZeroRows(
                rows,
                row => row.Level,
                row => row.IsGroup,
                row => row.AmountMinor == 0,
                row => $"Profit and loss row '{row.Code} {row.Name}' skips a level.")
            : rows;

        return ReportTreeFilter.FilterAndSort(shaped, options.FindQuery, options.SortMode);
    }

    /// <summary>
    /// Shapes balance-sheet rows for display. Zero-balance rows, including zero
    /// synthetic retained-earnings rows, are hidden; sections and groups with
    /// no visible descendants are pruned. Find/sort then shapes the remaining
    /// tree while preserving section order and synthetic earnings placement.
    /// Report totals are unchanged.
    /// </summary>
    public static IReadOnlyList<BalanceSheetRow> ShapeBalanceSheetRows(
        IReadOnlyList<BalanceSheetRow> rows,
        BalanceSheetDisplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);

        IReadOnlyList<BalanceSheetRow> shaped = options.HideZeroRows
            ? FilterZeroRows(
                rows,
                row => row.Level,
                row => row.IsGroup,
                row => row.AmountMinor == 0,
                row => $"Balance sheet row '{row.Code} {row.Name}' skips a level.")
            : rows;

        return ReportTreeFilter.FilterAndSort(shaped, options.FindQuery, options.SortMode);
    }

    private static bool IsZero(TrialBalanceRow row) =>
        row.OpeningMinor == 0
        && row.DebitMinor == 0
        && row.CreditMinor == 0
        && row.ClosingMinor == 0;

    private static List<T> FilterZeroRows<T>(
        IReadOnlyList<T> rows,
        Func<T, int> level,
        Func<T, bool> isGroup,
        Func<T, bool> isZero,
        Func<T, string> skipMessage)
    {
        var roots = new List<Node<T>>();
        var stack = new List<Node<T>>();

        foreach (var row in rows)
        {
            var rowLevel = level(row);
            if (rowLevel > stack.Count)
            {
                throw new InvalidOperationException(skipMessage(row));
            }

            while (stack.Count > rowLevel)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            var node = new Node<T>(row);
            if (stack.Count == 0)
            {
                roots.Add(node);
            }
            else
            {
                stack[^1].Children.Add(node);
            }

            stack.Add(node);
        }

        var result = new List<T>(rows.Count);
        foreach (var root in roots)
        {
            AppendVisible(root, result, isGroup, isZero);
        }

        return result;
    }

    private static bool AppendVisible<T>(
        Node<T> node,
        List<T> result,
        Func<T, bool> isGroup,
        Func<T, bool> isZero)
    {
        var row = node.Row;
        if (isGroup(row) && node.Children.Count > 0)
        {
            // Collect children first so an empty group is pruned before the
            // group row itself is emitted.
            var descendants = new List<T>();
            foreach (var child in node.Children)
            {
                AppendVisible(child, descendants, isGroup, isZero);
            }

            if (descendants.Count == 0)
            {
                return false;
            }

            result.Add(row);
            result.AddRange(descendants);
            return true;
        }

        if (isZero(row))
        {
            return false;
        }

        result.Add(row);
        return true;
    }

    private sealed class Node<T>(T row)
    {
        public T Row { get; } = row;

        public List<Node<T>> Children { get; } = [];
    }
}
