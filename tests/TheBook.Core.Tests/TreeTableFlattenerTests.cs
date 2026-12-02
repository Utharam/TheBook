using TheBook.Core;

namespace TheBook.Core.Tests;

public class TreeTableFlattenerTests
{
    [Fact]
    public void Flattener_includes_children_only_when_expanded()
    {
        var child = new TreeTableRow(1, false, false, new[] { "1000" });
        var group = new TreeTableRow(0, true, true, new[] { "Assets" }, new[] { child });
        Assert.Equal(new[] { group, child }, TreeTableFlattener.Flatten(new[] { group }, r => r.IsExpanded));
        group = group with { IsExpanded = false };
        Assert.Equal(new[] { group }, TreeTableFlattener.Flatten(new[] { group }, r => r.IsExpanded));
    }

    [Fact]
    public void Flattener_walks_nested_levels_in_document_order()
    {
        var grandchild = new TreeTableRow(2, false, false, new[] { "1010" });
        var child = new TreeTableRow(1, true, true, new[] { "Cash" }, new[] { grandchild });
        var group = new TreeTableRow(0, true, true, new[] { "Assets" }, new[] { child });

        var flattened = TreeTableFlattener.Flatten(new[] { group }, r => r.IsExpanded);

        Assert.Equal(new[] { group, child, grandchild }, flattened);
    }

    [Fact]
    public void Flattener_collapses_only_the_toggled_level()
    {
        var leaf = new TreeTableRow(2, false, false, new[] { "1010" });
        var collapsedChild = new TreeTableRow(1, true, false, new[] { "Cash" }, new[] { leaf });
        var expandedChild = new TreeTableRow(1, true, true, new[] { "Bank" }, new[] { leaf });
        var group = new TreeTableRow(0, true, true, new[] { "Assets" }, new[] { collapsedChild, expandedChild });

        var flattened = TreeTableFlattener.Flatten(new[] { group }, r => r.IsExpanded);

        Assert.Equal(new[] { group, collapsedChild, expandedChild, leaf }, flattened);
    }

    [Fact]
    public void Flattener_keeps_leaf_children_untouched()
    {
        var child = new TreeTableRow(1, false, false, new[] { "1000" }, new[] { new TreeTableRow(2, false, false, new[] { "ignored" }) });
        var flattened = TreeTableFlattener.Flatten(new[] { child }, r => r.IsExpanded);

        Assert.Equal(new[] { child }, flattened);
    }

    [Fact]
    public void Flattener_requires_rows_and_predicate()
    {
        Assert.Throws<ArgumentNullException>(() => TreeTableFlattener.Flatten(null!, r => r.IsExpanded));
        Assert.Throws<ArgumentNullException>(() => TreeTableFlattener.Flatten([], null!));
    }
}
