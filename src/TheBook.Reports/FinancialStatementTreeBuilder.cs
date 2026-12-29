using System.Globalization;
using TheBook.Core;

namespace TheBook.Reports;

/// <summary>
/// The nested tree-table rows for a financial statement, plus the row-to-account mapping
/// the UI uses to persist expansion state.
/// </summary>
public sealed record StatementTree(
    IReadOnlyList<TreeTableRow> Roots,
    IReadOnlyDictionary<TreeTableRow, Guid> AccountIds);

/// <summary>
/// Converts profit-and-loss or balance-sheet rows into the two-column tree the report
/// pages render (account, amount). Section and retained-earnings rows participate as
/// ordinary display rows; amounts keep their natural sign and zero renders as a dash.
/// </summary>
public static class FinancialStatementTreeBuilder
{
    public static StatementTree BuildProfitAndLoss(
        IReadOnlyList<ProfitAndLossRow> rows,
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider)
    {
        return BuildProfitAndLoss(
            rows,
            settings,
            expandedAccountIds,
            formatProvider,
            ProfitAndLossDisplayOptions.Default,
            0);
    }

    /// <summary>
    /// Builds the profit-and-loss tree with display options applied. When
    /// common-size is enabled, the percentage is each row's amount as a share
    /// of total revenue (the <paramref name="revenueMinor"/> denominator).
    /// </summary>
    public static StatementTree BuildProfitAndLoss(
        IReadOnlyList<ProfitAndLossRow> rows,
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider,
        ProfitAndLossDisplayOptions options,
        long revenueMinor)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);

        var shapedRows = ReportShaping.ShapeProfitAndLossRows(rows, options);
        return StatementTreeBuilder.Build(
            shapedRows.Select(row => new StatementRow(
                row.Level,
                row.IsGroup,
                row.AccountId,
                Label(row.Code, row.Name),
                row.AmountMinor,
                options.ShowCommonSize,
                options.ShowCommonSize
                    ? ReportShaping.CommonSizePercent(row.AmountMinor, revenueMinor)
                    : null)).ToList(),
            settings,
            expandedAccountIds,
            formatProvider);
    }

    public static StatementTree BuildBalanceSheet(
        IReadOnlyList<BalanceSheetRow> rows,
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider)
    {
        return BuildBalanceSheet(
            rows,
            settings,
            expandedAccountIds,
            formatProvider,
            BalanceSheetDisplayOptions.Default,
            0);
    }

    /// <summary>
    /// Builds the balance-sheet tree with display options applied. When
    /// common-size is enabled, the percentage is each row's amount as a share
    /// of total assets (the <paramref name="totalAssetsMinor"/> denominator).
    /// </summary>
    public static StatementTree BuildBalanceSheet(
        IReadOnlyList<BalanceSheetRow> rows,
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider,
        BalanceSheetDisplayOptions options,
        long totalAssetsMinor)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);

        var shapedRows = ReportShaping.ShapeBalanceSheetRows(rows, options);
        return StatementTreeBuilder.Build(
            shapedRows.Select(row => new StatementRow(
                row.Level,
                row.IsGroup,
                row.AccountId,
                Label(row.Code, row.Name),
                row.AmountMinor,
                options.ShowCommonSize,
                options.ShowCommonSize
                    ? ReportShaping.CommonSizePercent(row.AmountMinor, totalAssetsMinor)
                    : null)).ToList(),
            settings,
            expandedAccountIds,
            formatProvider);
    }

    private static string Label(string code, string name) =>
        string.IsNullOrWhiteSpace(code) ? name : $"{code} {name}";
}

internal sealed record StatementRow(
    int Level,
    bool IsGroup,
    Guid AccountId,
    string Label,
    long AmountMinor,
    bool IncludeCommonSize = false,
    decimal? CommonSizePercent = null);

internal static class StatementTreeBuilder
{
    public static StatementTree Build(
        IReadOnlyList<StatementRow> rows,
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(expandedAccountIds);
        ArgumentNullException.ThrowIfNull(formatProvider);

        var mapper = new TreeMapper(settings, expandedAccountIds, formatProvider);
        return mapper.Build(rows);
    }

    private sealed class TreeMapper(
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider)
    {
        private readonly List<(StatementRow Row, List<TreeNode> Children)> _stack = [];
        private readonly List<TreeNode> _roots = [];

        public StatementTree Build(IReadOnlyList<StatementRow> rows)
        {
            foreach (var row in rows)
            {
                if (row.Level > _stack.Count)
                {
                    throw new InvalidOperationException(
                        $"Statement row '{row.Label}' skips from level {_stack.Count} to {row.Level}.");
                }

                var node = new TreeNode(row);
                Attach(node);
            }

            var accountIds = new Dictionary<TreeTableRow, Guid>();
            var materialized = _roots.Select(node => Materialize(node, accountIds)).ToList();
            return new StatementTree(materialized, accountIds);
        }

        private void Attach(TreeNode node)
        {
            // Parents always precede children in the report's document order.
            while (_stack.Count > node.Row.Level)
            {
                _stack.RemoveAt(_stack.Count - 1);
            }

            if (_stack.Count == 0)
            {
                _roots.Add(node);
            }
            else
            {
                _stack[^1].Children.Add(node);
            }

            _stack.Add((node.Row, node.Children));
        }

        private TreeTableRow Materialize(TreeNode node, Dictionary<TreeTableRow, Guid> accountIds)
        {
            var row = node.Row;
            var children = node.Children.Count == 0
                ? null
                : node.Children.Select(child => Materialize(child, accountIds)).ToList();

            var cells = new List<string>
            {
                row.Label,
                AmountCell(row.AmountMinor),
            };
            if (row.IncludeCommonSize)
            {
                cells.Add(ReportShaping.FormatCommonSizePercent(
                    row.CommonSizePercent,
                    formatProvider));
            }

            var tableRow = new TreeTableRow(
                row.Level,
                row.IsGroup,
                row.IsGroup && expandedAccountIds.Contains(row.AccountId),
                cells,
                children);
            accountIds[tableRow] = row.AccountId;
            return tableRow;
        }

        private string AmountCell(long amount) =>
            amount == 0
                ? "\u2014"
                : new Money(amount, settings.DecimalPlaces, settings.Currency).Format(formatProvider);
    }

    private sealed class TreeNode(StatementRow row)
    {
        public StatementRow Row { get; } = row;

        public List<TreeNode> Children { get; } = [];
    }
}
