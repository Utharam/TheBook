using System.Globalization;
using TheBook.Core;

namespace TheBook.Reports;

/// <summary>
/// The nested tree-table rows for one trial balance, plus the row-to-account
/// mapping the UI needs to persist expansion state per account.
/// </summary>
public sealed record TrialBalanceTree(
    IReadOnlyList<TreeTableRow> Roots,
    IReadOnlyDictionary<TreeTableRow, Guid> AccountIds);

/// <summary>
/// Converts the flat, document-order trial balance rows into the nested
/// <see cref="TreeTableRow"/> shape the tree-table control renders. Group rows
/// carry the service's rolled-up values beside their descendant leaves; every
/// report row appears exactly once, so nothing is double-counted on display.
/// Balances carry their Dr/Cr side; zero renders as a dash.
/// </summary>
public static class TrialBalanceTreeBuilder
{
    public static TrialBalanceTree Build(
        IReadOnlyList<TrialBalanceRow> rows,
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(expandedAccountIds);
        ArgumentNullException.ThrowIfNull(formatProvider);

        var builder = new TreeBuilder(settings, expandedAccountIds, formatProvider);
        return builder.Build(rows);
    }

    private sealed class TreeBuilder(
        BookSettings settings,
        IReadOnlyCollection<Guid> expandedAccountIds,
        CultureInfo formatProvider)
    {
        private readonly List<(TrialBalanceRow Row, List<TreeNode> Children)> _stack = [];
        private readonly List<TreeNode> _roots = [];

        public TrialBalanceTree Build(IReadOnlyList<TrialBalanceRow> rows)
        {
            foreach (var row in rows)
            {
                var node = new TreeNode(row);
                Attach(node);
                if (node.Row.Level > _stack.Count)
                {
                    throw new InvalidOperationException(
                        $"Trial balance row '{row.Code}' skips from level {_stack.Count} to {row.Level}.");
                }
            }

            var accountIds = new Dictionary<TreeTableRow, Guid>();
            var materialized = _roots.Select(node => Materialize(node, accountIds)).ToList();
            return new TrialBalanceTree(materialized, accountIds);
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

            var cells = new[]
            {
                $"{row.Code} {row.Name}",
                BalanceCell(row.OpeningMinor),
                MagnitudeCell(row.DebitMinor),
                MagnitudeCell(row.CreditMinor),
                BalanceCell(row.ClosingMinor),
            };

            var tableRow = new TreeTableRow(
                row.Level,
                row.IsGroup,
                row.IsGroup && expandedAccountIds.Contains(row.AccountId),
                cells,
                children);
            accountIds[tableRow] = row.AccountId;
            return tableRow;
        }

        private string BalanceCell(long signed)
        {
            var (magnitude, side) = BalanceSide.FromSigned(signed);
            return magnitude == 0 ? "\u2014" : $"{Amount(magnitude)} {side}";
        }

        private string MagnitudeCell(long magnitude) => magnitude == 0 ? "\u2014" : Amount(magnitude);

        private string Amount(long magnitude) =>
            new Money(magnitude, settings.DecimalPlaces, settings.Currency).Format(formatProvider);
    }

    private sealed class TreeNode(TrialBalanceRow row)
    {
        public TrialBalanceRow Row { get; } = row;

        public List<TreeNode> Children { get; } = [];
    }
}
