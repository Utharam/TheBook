using System.Globalization;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

/// <summary>
/// The trial balance report arrives as flat rows in document order; the
/// builder turns them into the nested TreeTableRow shape the tree-table
/// control renders, with side-formatted balances.
/// </summary>
public sealed class TrialBalanceTreeBuilderTests : ReportTestBase
{
    private static readonly BookSettings TreeSettings = new("Test Books", "USD", 2, 1, new DateOnly(2026, 1, 1));

    [Fact]
    public void Builds_a_nested_tree_from_flat_document_order_rows()
    {
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var accumulatedId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            new(assetsId, null, "1000", "Assets", AccountType.Asset, true, 0, -40000, 5000, 0, -35000),
            new(cashId, assetsId, "1100", "Cash", AccountType.Asset, false, 1, -50000, 5000, 0, -45000),
            new(accumulatedId, assetsId, "1590", "Accumulated Depreciation", AccountType.Asset, false, 1, 10000, 0, 0, 10000),
        };

        var tree = TrialBalanceTreeBuilder.Build(rows, TreeSettings, [], CultureInfo.InvariantCulture);

        var root = Assert.Single(tree.Roots);
        Assert.True(root.IsGroup);
        Assert.False(root.IsExpanded);
        Assert.Equal(2, root.Children!.Count);
        Assert.Equal(["1000 Assets", "400.00 Dr", "50.00", "\u2014", "350.00 Dr"], root.Cells);
        Assert.Equal(["1100 Cash", "500.00 Dr", "50.00", "\u2014", "450.00 Dr"], root.Children[0].Cells);
        Assert.Equal(["1590 Accumulated Depreciation", "100.00 Cr", "\u2014", "\u2014", "100.00 Cr"], root.Children[1].Cells);
    }

    [Fact]
    public void Leaf_rows_have_no_children_and_keep_their_level()
    {
        var leaf = new TrialBalanceRow(
            Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, 0, 0, 0, 10000, 10000);

        var tree = TrialBalanceTreeBuilder.Build([leaf], TreeSettings, [], CultureInfo.InvariantCulture);

        var root = Assert.Single(tree.Roots);
        Assert.False(root.IsGroup);
        Assert.Equal(0, root.Level);
        Assert.True(root.Children is null or { Count: 0 });
    }

    [Fact]
    public void Expanded_account_ids_seed_the_group_rows()
    {
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            new(assetsId, null, "1000", "Assets", AccountType.Asset, true, 0, -40000, 0, 0, -40000),
            new(cashId, assetsId, "1100", "Cash", AccountType.Asset, false, 1, -40000, 0, 0, -40000),
        };

        var collapsed = TrialBalanceTreeBuilder.Build(rows, TreeSettings, [], CultureInfo.InvariantCulture);
        var expanded = TrialBalanceTreeBuilder.Build(rows, TreeSettings, [assetsId], CultureInfo.InvariantCulture);

        Assert.False(collapsed.Roots[0].IsExpanded);
        Assert.True(expanded.Roots[0].IsExpanded);
        Assert.False(expanded.Roots[0].Children![0].IsExpanded);
    }

    [Fact]
    public void Zero_amounts_render_as_a_dash()
    {
        var row = new TrialBalanceRow(
            Guid.NewGuid(), null, "1000", "Idle", AccountType.Asset, false, 0, 0, 0, 0, 0);

        var tree = TrialBalanceTreeBuilder.Build([row], TreeSettings, [], CultureInfo.InvariantCulture);

        Assert.Equal(["1000 Idle", "\u2014", "\u2014", "\u2014", "\u2014"], tree.Roots[0].Cells);
    }

    [Fact]
    public void Every_report_row_appears_exactly_once_in_the_flattened_tree()
    {
        // Guards the double-count display bug: a fully expanded flattening must
        // contain one row per report row, so group rollups sit beside leaves
        // without duplicating anything.
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var salesId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            new(assetsId, null, "1000", "Assets", AccountType.Asset, true, 0, -40000, 0, 0, -40000),
            new(cashId, assetsId, "1100", "Cash", AccountType.Asset, false, 1, -40000, 0, 0, -40000),
            new(salesId, null, "4000", "Sales", AccountType.Revenue, false, 0, 40000, 0, 0, 40000),
        };

        var tree = TrialBalanceTreeBuilder.Build(rows, TreeSettings, [assetsId], CultureInfo.InvariantCulture);
        var flattened = TreeTableFlattener.Flatten(tree.Roots, r => r.IsExpanded);

        Assert.Equal(rows.Count, flattened.Count);
        Assert.Equal(400.00m, ExtractMagnitude(tree.Roots[1].Cells[4])); // Sales closing, credit side
    }

    [Fact]
    public void Account_ids_map_each_row_to_its_account()
    {
        var assetsId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var rows = new List<TrialBalanceRow>
        {
            new(assetsId, null, "1000", "Assets", AccountType.Asset, true, 0, -40000, 0, 0, -40000),
            new(cashId, assetsId, "1100", "Cash", AccountType.Asset, false, 1, -40000, 0, 0, -40000),
        };

        var tree = TrialBalanceTreeBuilder.Build(rows, TreeSettings, [], CultureInfo.InvariantCulture);

        Assert.Equal(assetsId, tree.AccountIds[tree.Roots[0]]);
        Assert.Equal(cashId, tree.AccountIds[tree.Roots[0].Children![0]]);
    }

    [Fact]
    public async Task Tree_from_a_real_report_keeps_the_service_rollup_on_group_rows()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var assetsId = await InsertAsync(session, NewAccount("1000", "Assets", AccountType.Asset, isGroup: true));
        var cash = await InsertAsync(session, NewAccount("1100", "Cash", AccountType.Asset, parentId: assetsId));
        var capital = await InsertAsync(session, NewAccount("3000", "Capital", AccountType.Equity));
        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -40000),
                (capital, 40000)));

        var report = await new TrialBalanceService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2027, 3, 31));

        var tree = TrialBalanceTreeBuilder.Build(report.Rows, session.Settings, [], CultureInfo.InvariantCulture);

        var assets = tree.Roots.Single(r => r.Cells[0].StartsWith("1000 ", StringComparison.Ordinal));
        var reportRow = report.Rows.Single(r => r.Code == "1000" && r.IsGroup);
        var expected = BalanceSide.FromSigned(reportRow.ClosingMinor);
        Assert.Equal(
            new Money(expected.Magnitude, session.Settings.DecimalPlaces, session.Settings.Currency)
                .Format(CultureInfo.InvariantCulture) + " " + expected.Side,
            assets.Cells[4]);
    }

    [Fact]
    public void Requires_rows_settings_and_provider()
    {
        var row = new TrialBalanceRow(
            Guid.NewGuid(), null, "1000", "Idle", AccountType.Asset, false, 0, 0, 0, 0, 0);

        Assert.Throws<ArgumentNullException>(
            () => TrialBalanceTreeBuilder.Build(null!, TreeSettings, [], CultureInfo.InvariantCulture));
        Assert.Throws<ArgumentNullException>(
            () => TrialBalanceTreeBuilder.Build([row], null!, [], CultureInfo.InvariantCulture));
        Assert.Throws<ArgumentNullException>(
            () => TrialBalanceTreeBuilder.Build([row], TreeSettings, null!, CultureInfo.InvariantCulture));
        Assert.Throws<ArgumentNullException>(
            () => TrialBalanceTreeBuilder.Build([row], TreeSettings, [], null!));
    }

    private static decimal ExtractMagnitude(string cell)
    {
        var number = cell.Split(' ')[0];
        return decimal.Parse(number, NumberStyles.Number, CultureInfo.InvariantCulture);
    }
}
