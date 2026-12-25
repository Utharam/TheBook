namespace TheBook.Core;

/// <summary>
/// A single row of a tree table: an indent level, optional group state, the
/// visible cells, and the child rows hidden until the group is expanded.
/// </summary>
public sealed record TreeTableRow(
    int Level,
    bool IsGroup,
    bool IsExpanded,
    IReadOnlyList<string> Cells,
    IReadOnlyList<TreeTableRow>? Children = null)
{
    /// <summary>Readable row name for screen readers instead of the record dump.</summary>
    public override string ToString() =>
        string.Join("  ", Cells.Where(cell => !string.IsNullOrWhiteSpace(cell)));
}

/// <summary>
/// Flattens a tree of rows into the visible list, in document order.
/// Group rows that satisfy <paramref name="isExpanded"/> expose their
/// children; collapsed groups hide them.
/// </summary>
public static class TreeTableFlattener
{
    public static IReadOnlyList<TreeTableRow> Flatten(
        IReadOnlyList<TreeTableRow> roots,
        Func<TreeTableRow, bool> isExpanded)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(isExpanded);

        var rows = new List<TreeTableRow>();
        Append(roots, isExpanded, rows);
        return rows;
    }

    private static void Append(
        IReadOnlyList<TreeTableRow> rows,
        Func<TreeTableRow, bool> isExpanded,
        List<TreeTableRow> result)
    {
        foreach (var row in rows)
        {
            result.Add(row);
            if (row.IsGroup
                && isExpanded(row)
                && row.Children is { Count: > 0 } children)
            {
                Append(children, isExpanded, result);
            }
        }
    }
}
