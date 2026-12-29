using TheBook.Core.CostCentres;
using TheBook.Reports;

namespace TheBook.Reports.Tests;

public sealed class CostCentreSummaryBuilderTests
{
    private static readonly Guid CatDept = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid CatProj = Guid.Parse("10000000-0000-0000-0000-000000000002");

    private static readonly Guid GrpRoot = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid GrpSub = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid LeafNorth = Guid.Parse("20000000-0000-0000-0000-000000000003");
    private static readonly Guid LeafSouth = Guid.Parse("20000000-0000-0000-0000-000000000004");
    private static readonly Guid LeafInactive = Guid.Parse("20000000-0000-0000-0000-000000000005");
    private static readonly Guid LeafProjA = Guid.Parse("20000000-0000-0000-0000-000000000006");

    private static readonly Guid ExpenseRent = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid ExpensePower = Guid.Parse("30000000-0000-0000-0000-000000000002");

    [Fact]
    public void EmptyInputs_ReturnZeroSummary()
    {
        var summary = CostCentreSummaryBuilder.Build([], [], [], []);

        Assert.Empty(summary.Categories);
        Assert.Equal(0, summary.TotalLineAmountMinor);
        Assert.Equal(0, summary.LineCount);
        Assert.Equal(0, summary.AllocationCount);
    }

    [Fact]
    public void HierarchyRollup_DoesNotDoubleCount_AndEmitsUnallocatedTieOut()
    {
        var categories = new[]
        {
            new CostCategoryInfo(CatDept, "Departments", IsActive: true, SortOrder: 1)
        };
        var centres = new[]
        {
            new CostCentreInfo(GrpRoot, CatDept, null, "Sales", "S", IsGroup: true, IsActive: true, SortOrder: 1),
            new CostCentreInfo(GrpSub, CatDept, GrpRoot, "Field", "S1", IsGroup: true, IsActive: true, SortOrder: 1),
            new CostCentreInfo(LeafSouth, CatDept, GrpSub, "South", "S1B", IsGroup: false, IsActive: true, SortOrder: 2),
            new CostCentreInfo(LeafNorth, CatDept, GrpSub, "North", "S1A", IsGroup: false, IsActive: true, SortOrder: 1),
            new CostCentreInfo(LeafInactive, CatDept, GrpRoot, "Legacy", null, IsGroup: false, IsActive: false, SortOrder: 2)
        };

        var l1 = Guid.NewGuid();
        var l2 = Guid.NewGuid();
        var l3 = Guid.NewGuid();
        var lines = new[]
        {
            new CostCentreLineItem(l1, new(2026, 4, 1), ExpenseRent, -1000),  // split: North -600, South -400
            new CostCentreLineItem(l2, new(2026, 4, 5), ExpenseRent, -300),   // inactive historical centre: Legacy -300
            new CostCentreLineItem(l3, new(2026, 4, 10), ExpensePower, -250)  // completely unallocated
        };
        var allocs = new[]
        {
            new CostCentreAllocationEntry(l1, new(2026, 4, 1), ExpenseRent, LeafNorth, -600),
            new CostCentreAllocationEntry(l1, new(2026, 4, 1), ExpenseRent, LeafSouth, -400),
            new CostCentreAllocationEntry(l2, new(2026, 4, 5), ExpenseRent, LeafInactive, -300)
        };

        var summary = CostCentreSummaryBuilder.Build(categories, centres, lines, allocs);

        Assert.Equal(-1550, summary.TotalLineAmountMinor);
        Assert.Equal(1550, summary.TotalLineDebitMinor);
        Assert.Equal(0, summary.TotalLineCreditMinor);
        var dept = Assert.Single(summary.Categories);

        // Tie-out invariant: allocated + unallocated == total line amount.
        Assert.Equal(-1300, dept.AllocatedTotalMinor);
        Assert.Equal(-250, dept.UnallocatedMinor);
        Assert.Equal(-1550, dept.TotalMinor);
        Assert.Equal(dept.TotalMinor, dept.AllocatedTotalMinor + dept.UnallocatedMinor);

        // Document order: Sales -> Field -> North -> South -> Legacy -> Unallocated.
        Assert.Equal(
            ["Sales", "Field", "North", "South", "Legacy", "Unallocated"],
            dept.Rows.Select(r => r.Name).ToArray());

        // Group rollups equal sum of descendant leaves (no double counting).
        var salesRow = dept.Rows[0];
        Assert.True(salesRow.IsGroup);
        Assert.Equal(-1300, salesRow.NetSignedMinor);
        Assert.Equal(1300, salesRow.DebitMinor);

        var fieldRow = dept.Rows[1];
        Assert.Equal(-1000, fieldRow.NetSignedMinor);

        var legacyRow = dept.Rows[4];
        Assert.False(legacyRow.IsActive);
        Assert.Equal(-300, legacyRow.NetSignedMinor);

        var unallocRow = dept.Rows[5];
        Assert.True(unallocRow.IsUnallocated);
        Assert.Equal(-250, unallocRow.NetSignedMinor);
    }

    [Fact]
    public void NegativesContraAndReversals_TieOutAndPreserveMovements()
    {
        var categories = new[] { new CostCategoryInfo(CatDept, "Primary", true, 0) };
        var centres = new[] { new CostCentreInfo(LeafNorth, CatDept, null, "North", "N", false, true, 0) };

        var lOrig = Guid.NewGuid();
        var lRev = Guid.NewGuid();
        var lContra = Guid.NewGuid();
        var lines = new[]
        {
            new CostCentreLineItem(lOrig, new(2026, 4, 1), ExpenseRent, -1000),
            new CostCentreLineItem(lRev, new(2026, 4, 2), ExpenseRent, 1000),
            new CostCentreLineItem(lContra, new(2026, 4, 3), ExpensePower, 200)
        };
        var allocs = new[]
        {
            new CostCentreAllocationEntry(lOrig, new(2026, 4, 1), ExpenseRent, LeafNorth, -1000),
            new CostCentreAllocationEntry(lRev, new(2026, 4, 2), ExpenseRent, LeafNorth, 1000),
            new CostCentreAllocationEntry(lContra, new(2026, 4, 3), ExpensePower, LeafNorth, 200)
        };

        var summary = CostCentreSummaryBuilder.Build(categories, centres, lines, allocs);
        var dept = Assert.Single(summary.Categories);
        var north = dept.Rows.Single(r => r.CostCentreId == LeafNorth);

        Assert.Equal(1000, north.DebitMinor);
        Assert.Equal(1200, north.CreditMinor);
        Assert.Equal(200, north.NetSignedMinor);
        Assert.Equal(0, dept.UnallocatedMinor);
        Assert.Equal(200, dept.TotalMinor);
    }

    [Fact]
    public void MultipleCategories_AndFilters_TieOutIndependently()
    {
        var categories = new[]
        {
            new CostCategoryInfo(CatProj, "Projects", true, 2),
            new CostCategoryInfo(CatDept, "Departments", true, 1)
        };
        var centres = new[]
        {
            new CostCentreInfo(LeafNorth, CatDept, null, "North", "N", false, true, 0),
            new CostCentreInfo(LeafProjA, CatProj, null, "Proj A", "P", false, true, 0)
        };

        var l1 = Guid.NewGuid();
        var lOutOfRange = Guid.NewGuid();
        var lines = new[]
        {
            new CostCentreLineItem(l1, new(2026, 4, 10), ExpenseRent, -1000),
            new CostCentreLineItem(lOutOfRange, new(2026, 5, 10), ExpenseRent, -500)
        };
        var allocs = new[]
        {
            new CostCentreAllocationEntry(l1, new(2026, 4, 10), ExpenseRent, LeafNorth, -600),
            new CostCentreAllocationEntry(l1, new(2026, 4, 10), ExpenseRent, LeafProjA, -1000),
            new CostCentreAllocationEntry(lOutOfRange, new(2026, 5, 10), ExpenseRent, LeafNorth, -500)
        };

        var summary = CostCentreSummaryBuilder.Build(
            categories,
            centres,
            lines,
            allocs,
            new CostCentreSummaryFilter(From: new(2026, 4, 1), To: new(2026, 4, 30)));

        Assert.Equal(-1000, summary.TotalLineAmountMinor);
        Assert.Equal(["Departments", "Projects"], summary.Categories.Select(c => c.CategoryName).ToArray());

        var dept = summary.Categories[0];
        Assert.Equal(-600, dept.AllocatedTotalMinor);
        Assert.Equal(-400, dept.UnallocatedMinor);

        var proj = summary.Categories[1];
        Assert.Equal(-1000, proj.AllocatedTotalMinor);
        Assert.Equal(0, proj.UnallocatedMinor);

        // HideZeroRows hides the zero Unallocated row in Projects.
        var hidden = CostCentreSummaryBuilder.Build(
            categories,
            centres,
            lines,
            allocs,
            new CostCentreSummaryFilter(From: new(2026, 4, 1), To: new(2026, 4, 30), CategoryId: CatProj, HideZeroRows: true));
        var onlyProj = Assert.Single(hidden.Categories);
        Assert.DoesNotContain(onlyProj.Rows, r => r.IsUnallocated);
        Assert.Equal(0, onlyProj.UnallocatedMinor);
    }

    [Fact]
    public void Cycle_AndUnknownCentre_AndDuplicateLineId_ThrowInvalidOperation()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var cats = new[] { new CostCategoryInfo(CatDept, "Dept", true, 0) };
        var cycle = new[]
        {
            new CostCentreInfo(a, CatDept, b, "A", null, true, true, 0),
            new CostCentreInfo(b, CatDept, a, "B", null, true, true, 1)
        };
        Assert.Throws<InvalidOperationException>(() =>
            CostCentreSummaryBuilder.Build(cats, cycle, [], []));

        var lineId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() =>
            CostCentreSummaryBuilder.Build(
                cats,
                [],
                [new(lineId, new(2026, 4, 1), ExpenseRent, -100)],
                [new(lineId, new(2026, 4, 1), ExpenseRent, Guid.NewGuid(), -100)]));

        Assert.Throws<InvalidOperationException>(() =>
            CostCentreSummaryBuilder.Build(
                cats,
                [],
                [
                    new(lineId, new(2026, 4, 1), ExpenseRent, -100),
                    new(lineId, new(2026, 4, 1), ExpenseRent, -100)
                ],
                []));
    }
}
