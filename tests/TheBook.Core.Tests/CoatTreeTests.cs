using TheBook.Core;

namespace TheBook.Core.Tests;

public class CoatTreeTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static Account Acc(int n, int? parent, bool isGroup = true,
        AccountType type = AccountType.Asset, string? code = null)
        => new(Id(n), parent is int p ? Id(p) : null, code ?? $"A{n}", $"Account {n}",
            type, isGroup, true, null);

    [Fact]
    public void Coat_tree_rejects_posting_account_as_parent()
    {
        var accounts = new[] { Acc(1, null, isGroup: false), Acc(2, 1, isGroup: false) };

        Assert.Contains(CoatTree.Validate(accounts),
            e => e.Contains("parent", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Coat_tree_rejects_mixed_types()
    {
        var accounts = new[]
        {
            Acc(1, null, type: AccountType.Asset),
            Acc(2, 1, type: AccountType.Revenue)
        };

        Assert.Contains(CoatTree.Validate(accounts),
            e => e.Contains("type", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Coat_tree_rejects_duplicate_codes()
    {
        var accounts = new[] { Acc(1, null, code: "1000"), Acc(2, null, code: "1000") };

        Assert.Contains(CoatTree.Validate(accounts),
            e => e.Contains("code", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Coat_tree_rejects_cycles()
    {
        var accounts = new[] { Acc(1, 2), Acc(2, 1) };

        Assert.Contains(CoatTree.Validate(accounts),
            e => e.Contains("cycle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Coat_tree_rejects_missing_parent()
    {
        var accounts = new[] { Acc(1, 99) };

        Assert.Contains(CoatTree.Validate(accounts),
            e => e.Contains("parent", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Coat_tree_accepts_valid_hierarchy()
    {
        var accounts = new[]
        {
            Acc(1, null), Acc(2, 1, isGroup: false), Acc(3, 1), Acc(4, 3, isGroup: false)
        };

        Assert.Empty(CoatTree.Validate(accounts));
    }

    [Fact]
    public void Coat_tree_builds_nested_children()
    {
        var accounts = new[]
        {
            Acc(1, null), Acc(2, 1, isGroup: false), Acc(3, 1),
            Acc(4, 3, isGroup: false), Acc(5, null, isGroup: false)
        };

        var roots = CoatTree.Build(accounts);

        Assert.Equal(2, roots.Count);
        var root = roots.Single(r => r.Account.Id == Id(1));
        Assert.Equal(2, root.Children.Count);
        var group = root.Children.Single(c => c.Account.Id == Id(3));
        Assert.Single(group.Children);
        Assert.Equal(Id(4), group.Children[0].Account.Id);
    }

    [Fact]
    public void Coat_tree_rollup_sums_signed_leaves()
    {
        var accounts = new[]
        {
            Acc(1, null), Acc(2, 1, isGroup: false), Acc(3, 1),
            Acc(4, 3, isGroup: false), Acc(5, null, isGroup: false)
        };
        var signed = new Dictionary<Guid, long>
        {
            [Id(2)] = -100, [Id(4)] = 250, [Id(5)] = 999
        };

        Assert.Equal(150L, CoatTree.RollupSignedBalance(Id(1), signed, accounts));
        Assert.Equal(250L, CoatTree.RollupSignedBalance(Id(3), signed, accounts));
    }

    [Fact]
    public void Coat_tree_rollup_terminates_on_cycles_without_double_counting()
    {
        var accounts = new[] { Acc(10, 11, isGroup: false), Acc(11, 10, isGroup: false) };
        var signed = new Dictionary<Guid, long> { [Id(10)] = 10, [Id(11)] = 20 };

        Assert.Equal(30L, CoatTree.RollupSignedBalance(Id(10), signed, accounts));
    }
}
