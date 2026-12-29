namespace TheBook.Reports;

/// <summary>
/// In-report sort order for the trial balance, profit and loss, and balance
/// sheet. Amount sorts use the displayed magnitude (absolute value): absolute
/// closing balance for the trial balance, absolute row amount for the profit
/// and loss and balance sheet. Ties keep the report's original order.
/// </summary>
public enum ReportSortMode
{
    Default = 0,
    NameAscending = 1,
    NameDescending = 2,
    AmountHighLow = 3,
    AmountLowHigh = 4,
}

/// <summary>
/// Pure in-report find and sort shaping. Filtering is a case-insensitive
/// substring match on account code or name and keeps matching rows together
/// with their ancestor groups while pruning branches with no match. Sorting is
/// applied per sibling list so parents stay above their descendants; balance
/// sheet top-level sections keep their Assets / Liabilities / Equity order and
/// synthetic earnings rows stay after the sorted account rows in their section.
/// Neither operation changes row values or report totals.
/// </summary>
public static class ReportTreeFilter
{
    public static IReadOnlyList<TrialBalanceRow> FilterAndSort(
        IReadOnlyList<TrialBalanceRow> rows,
        string? query,
        ReportSortMode sortMode)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Apply(
            rows,
            query,
            sortMode,
            row => row.Code,
            row => row.Name,
            row => row.Level,
            row => row.IsGroup,
            _ => false,
            row => Math.Abs((decimal)row.ClosingMinor),
            preserveRootOrder: false,
            keepSyntheticLast: false,
            "Trial balance");
    }

    public static IReadOnlyList<ProfitAndLossRow> FilterAndSort(
        IReadOnlyList<ProfitAndLossRow> rows,
        string? query,
        ReportSortMode sortMode)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Apply(
            rows,
            query,
            sortMode,
            row => row.Code,
            row => row.Name,
            row => row.Level,
            row => row.IsGroup,
            _ => false,
            row => Math.Abs((decimal)row.AmountMinor),
            preserveRootOrder: false,
            keepSyntheticLast: false,
            "Profit and loss");
    }

    public static IReadOnlyList<BalanceSheetRow> FilterAndSort(
        IReadOnlyList<BalanceSheetRow> rows,
        string? query,
        ReportSortMode sortMode)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Apply(
            rows,
            query,
            sortMode,
            row => row.Code,
            row => row.Name,
            row => row.Level,
            row => row.IsGroup,
            row => row.IsSynthetic,
            row => Math.Abs((decimal)row.AmountMinor),
            preserveRootOrder: true,
            keepSyntheticLast: true,
            "Balance sheet");
    }

    private static IReadOnlyList<T> Apply<T>(
        IReadOnlyList<T> rows,
        string? query,
        ReportSortMode sortMode,
        Func<T, string?> code,
        Func<T, string?> name,
        Func<T, int> level,
        Func<T, bool> isGroup,
        Func<T, bool> isSynthetic,
        Func<T, decimal> amountMagnitude,
        bool preserveRootOrder,
        bool keepSyntheticLast,
        string reportName)
    {
        var term = query?.Trim() ?? string.Empty;
        var filtering = term.Length > 0;
        if (!filtering && sortMode == ReportSortMode.Default)
        {
            return rows;
        }

        var roots = BuildForest(rows, level, reportName);
        if (filtering)
        {
            roots = Filter(roots, row => Matches(code(row), name(row), term));
        }

        if (sortMode != ReportSortMode.Default)
        {
            Sort(
                roots,
                isRoot: true,
                sortMode,
                name,
                isSynthetic,
                amountMagnitude,
                preserveRootOrder,
                keepSyntheticLast);
        }

        if (roots.Count == 0)
        {
            return [];
        }

        var result = new List<T>(rows.Count);
        Append(roots, result);
        return result;
    }

    private static bool Matches(string? code, string? name, string term) =>
        (code?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
        || (name?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);

    private static List<Node<T>> BuildForest<T>(
        IReadOnlyList<T> rows,
        Func<T, int> level,
        string reportName)
    {
        var roots = new List<Node<T>>();
        var stack = new List<Node<T>>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var rowLevel = level(row);
            if (rowLevel > stack.Count)
            {
                throw new InvalidOperationException(
                    $"{reportName} row at index {index} skips a level.");
            }

            while (stack.Count > rowLevel)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            var node = new Node<T>(row, index);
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

        return roots;
    }

    private static List<Node<T>> Filter<T>(
        List<Node<T>> nodes,
        Func<T, bool> matches)
    {
        var result = new List<Node<T>>(nodes.Count);
        foreach (var node in nodes)
        {
            var children = Filter(node.Children, matches);
            if (matches(node.Row) || children.Count > 0)
            {
                result.Add(new Node<T>(node.Row, node.Index, children));
            }
        }

        return result;
    }

    private static void Sort<T>(
        List<Node<T>> nodes,
        bool isRoot,
        ReportSortMode sortMode,
        Func<T, string?> name,
        Func<T, bool> isSynthetic,
        Func<T, decimal> amountMagnitude,
        bool preserveRootOrder,
        bool keepSyntheticLast)
    {
        if (nodes.Count > 1 && sortMode != ReportSortMode.Default &&
            !(preserveRootOrder && isRoot))
        {
            if (keepSyntheticLast && !isRoot)
            {
                var synthetic = nodes.Where(node => isSynthetic(node.Row)).ToList();
                var regular = nodes.Where(node => !isSynthetic(node.Row)).ToList();
                SortSiblings(regular, sortMode, name, amountMagnitude);
                nodes.Clear();
                nodes.AddRange(regular);
                nodes.AddRange(synthetic);
            }
            else
            {
                SortSiblings(nodes, sortMode, name, amountMagnitude);
            }
        }

        foreach (var node in nodes)
        {
            Sort(
                node.Children,
                isRoot: false,
                sortMode,
                name,
                isSynthetic,
                amountMagnitude,
                preserveRootOrder,
                keepSyntheticLast);
        }
    }

    private static void SortSiblings<T>(
        List<Node<T>> nodes,
        ReportSortMode sortMode,
        Func<T, string?> name,
        Func<T, decimal> amountMagnitude)
    {
        if (nodes.Count < 2)
        {
            return;
        }

        IEnumerable<Node<T>> ordered = sortMode switch
        {
            ReportSortMode.NameAscending => nodes
                .OrderBy(node => name(node.Row), StringComparer.OrdinalIgnoreCase)
                .ThenBy(node => node.Index),
            ReportSortMode.NameDescending => nodes
                .OrderByDescending(node => name(node.Row), StringComparer.OrdinalIgnoreCase)
                .ThenBy(node => node.Index),
            ReportSortMode.AmountHighLow => nodes
                .OrderByDescending(node => amountMagnitude(node.Row))
                .ThenBy(node => node.Index),
            ReportSortMode.AmountLowHigh => nodes
                .OrderBy(node => amountMagnitude(node.Row))
                .ThenBy(node => node.Index),
            _ => nodes,
        };

        var result = ordered.ToList();
        nodes.Clear();
        nodes.AddRange(result);
    }

    private static void Append<T>(List<Node<T>> nodes, List<T> result)
    {
        foreach (var node in nodes)
        {
            result.Add(node.Row);
            Append(node.Children, result);
        }
    }

    private sealed class Node<T>(T row, int index, List<Node<T>>? children = null)
    {
        public T Row { get; } = row;

        public int Index { get; } = index;

        public List<Node<T>> Children { get; } = children ?? [];
    }
}
