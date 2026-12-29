using TheBook.Core.CostCentres;

namespace TheBook.Reports;

/// <summary>
/// A voucher line included in a cost-centre summary scope.
/// Negative amounts are debits; positive amounts are credits (matching <see cref="TheBook.Core.BalanceSide"/>).
/// </summary>
public sealed record CostCentreLineItem(
    Guid LineId,
    DateOnly Date,
    Guid AccountId,
    long LineAmountMinor);

/// <summary>
/// A posted cost-centre allocation entry associated with a voucher line.
/// </summary>
public sealed record CostCentreAllocationEntry(
    Guid LineId,
    DateOnly Date,
    Guid AccountId,
    Guid CostCentreId,
    long AmountMinor);

/// <summary>
/// Optional scope and display filters for <see cref="CostCentreSummaryBuilder"/>.
/// </summary>
public sealed record CostCentreSummaryFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    IReadOnlyCollection<Guid>? AccountIds = null,
    Guid? CategoryId = null,
    bool HideZeroRows = false);

/// <summary>
/// A single flattened row in a cost-centre category summary (group, leaf, or explicit Unallocated row).
/// </summary>
public sealed record CostCentreSummaryRow(
    Guid? CostCentreId,
    Guid? CategoryId,
    Guid? ParentId,
    string? Code,
    string Name,
    int Level,
    bool IsGroup,
    bool IsActive,
    bool IsUnallocated,
    long DebitMinor,
    long CreditMinor,
    long NetSignedMinor);

/// <summary>
/// Nested tree node for a cost-centre category summary.
/// </summary>
public sealed record CostCentreSummaryNode(
    CostCentreSummaryRow Row,
    IReadOnlyList<CostCentreSummaryNode> Children);

/// <summary>
/// Summary for a single cost category.
/// Invariant: <c>AllocatedTotalMinor + UnallocatedMinor == TotalMinor == CostCentreSummary.TotalLineAmountMinor</c>.
/// </summary>
public sealed record CostCentreCategorySummary(
    Guid CategoryId,
    string CategoryName,
    bool IsActive,
    IReadOnlyList<CostCentreSummaryNode> Roots,
    IReadOnlyList<CostCentreSummaryRow> Rows,
    CostCentreSummaryRow UnallocatedRow,
    long AllocatedDebitMinor,
    long AllocatedCreditMinor,
    long AllocatedTotalMinor,
    long UnallocatedMinor,
    long TotalMinor);

/// <summary>
/// Complete pure cost-centre summary across all included categories.
/// </summary>
public sealed record CostCentreSummary(
    IReadOnlyList<CostCentreCategorySummary> Categories,
    long TotalLineAmountMinor,
    long TotalLineDebitMinor,
    long TotalLineCreditMinor,
    int LineCount,
    int AllocationCount);

/// <summary>
/// Pure, database-free cost-centre summary builder with tree rollup semantics and explicit
/// <c>Unallocated</c> tie-out rows per category.
/// </summary>
/// <remarks>
/// Historical inactive cost centres and categories are always included when present in the
/// master lists (unless completely zero and <c>HideZeroRows</c> is set).
/// Allocations are summed strictly once at the category level and rolled up bottom-up without
/// double-counting groups versus leaves. Internal accumulation uses <see cref="Int128"/>.
/// </remarks>
public static class CostCentreSummaryBuilder
{
    public const string UnallocatedName = "Unallocated";

    /// <summary>
    /// Builds a deterministic cost-centre summary grouped by category and hierarchy.
    /// </summary>
    public static CostCentreSummary Build(
        IReadOnlyList<CostCategoryInfo> categories,
        IReadOnlyList<CostCentreInfo> costCentres,
        IReadOnlyList<CostCentreLineItem> lines,
        IReadOnlyList<CostCentreAllocationEntry> allocations,
        CostCentreSummaryFilter? filter = null)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(costCentres);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(allocations);

        filter ??= new CostCentreSummaryFilter();

        var categoryById = new Dictionary<Guid, CostCategoryInfo>();
        foreach (var category in categories)
        {
            if (!categoryById.TryAdd(category.Id, category))
                throw new InvalidOperationException($"Duplicate cost category id '{category.Id}'.");
        }

        var centreById = new Dictionary<Guid, CostCentreInfo>();
        var centresByCategory = new Dictionary<Guid, List<CostCentreInfo>>();
        foreach (var centre in costCentres)
        {
            if (!centreById.TryAdd(centre.Id, centre))
                throw new InvalidOperationException($"Duplicate cost centre id '{centre.Id}'.");
            if (!categoryById.ContainsKey(centre.CategoryId))
                throw new InvalidOperationException($"Cost centre '{centre.Name}' references unknown category '{centre.CategoryId}'.");

            if (!centresByCategory.TryGetValue(centre.CategoryId, out var list))
                centresByCategory[centre.CategoryId] = list = new List<CostCentreInfo>();
            list.Add(centre);
        }

        var accountFilter = filter.AccountIds is null ? null : new HashSet<Guid>(filter.AccountIds);
        var seenLineIds = new HashSet<Guid>();
        var eligibleLines = new Dictionary<Guid, CostCentreLineItem>();
        Int128 totalLineAmount = 0;
        Int128 totalLineDebit = 0;
        Int128 totalLineCredit = 0;

        foreach (var line in lines)
        {
            if (!seenLineIds.Add(line.LineId))
                throw new InvalidOperationException($"Duplicate voucher line id '{line.LineId}'.");

            if (filter.From is DateOnly from && line.Date < from)
                continue;
            if (filter.To is DateOnly to && line.Date > to)
                continue;
            if (accountFilter is not null && !accountFilter.Contains(line.AccountId))
                continue;

            eligibleLines[line.LineId] = line;
            totalLineAmount += line.LineAmountMinor;
            if (line.LineAmountMinor < 0)
                totalLineDebit += -(Int128)line.LineAmountMinor;
            else if (line.LineAmountMinor > 0)
                totalLineCredit += line.LineAmountMinor;
        }

        var selectedCategories = categories
            .Where(c => filter.CategoryId is null || c.Id == filter.CategoryId.Value)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Id)
            .ToList();

        var selectedCategoryIds = selectedCategories.Select(c => c.Id).ToHashSet();

        var directTotalsByCentre = new Dictionary<Guid, Totals>();
        var allocTotalsByCategory = new Dictionary<Guid, Totals>();
        var allocatedByCategoryAndLine = new Dictionary<(Guid CategoryId, Guid LineId), Int128>();
        var matchedAllocationCount = 0;

        foreach (var alloc in allocations)
        {
            if (!eligibleLines.ContainsKey(alloc.LineId))
                continue;

            if (!centreById.TryGetValue(alloc.CostCentreId, out var centre))
                throw new InvalidOperationException($"Allocation references unknown cost centre '{alloc.CostCentreId}'.");

            if (!selectedCategoryIds.Contains(centre.CategoryId))
                continue;

            matchedAllocationCount++;

            var centreTotals = directTotalsByCentre.GetValueOrDefault(centre.Id);
            directTotalsByCentre[centre.Id] = centreTotals.Add(alloc.AmountMinor);

            var categoryTotals = allocTotalsByCategory.GetValueOrDefault(centre.CategoryId);
            allocTotalsByCategory[centre.CategoryId] = categoryTotals.Add(alloc.AmountMinor);

            var lineKey = (centre.CategoryId, alloc.LineId);
            allocatedByCategoryAndLine[lineKey] =
                allocatedByCategoryAndLine.GetValueOrDefault(lineKey) + alloc.AmountMinor;
        }

        var categorySummaries = new List<CostCentreCategorySummary>(selectedCategories.Count);
        foreach (var category in selectedCategories)
        {
            var catCentres = centresByCategory.GetValueOrDefault(category.Id) ?? new List<CostCentreInfo>();
            var summary = BuildCategorySummary(
                category,
                catCentres,
                eligibleLines,
                directTotalsByCentre,
                allocTotalsByCategory.GetValueOrDefault(category.Id),
                allocatedByCategoryAndLine,
                totalLineAmount,
                filter.HideZeroRows);
            categorySummaries.Add(summary);
        }

        return new CostCentreSummary(
            categorySummaries,
            checked((long)totalLineAmount),
            checked((long)totalLineDebit),
            checked((long)totalLineCredit),
            eligibleLines.Count,
            matchedAllocationCount);
    }

    private static CostCentreCategorySummary BuildCategorySummary(
        CostCategoryInfo category,
        List<CostCentreInfo> centres,
        Dictionary<Guid, CostCentreLineItem> eligibleLines,
        Dictionary<Guid, Totals> directTotalsByCentre,
        Totals categoryAllocatedTotals,
        Dictionary<(Guid CategoryId, Guid LineId), Int128> allocatedByCategoryAndLine,
        Int128 totalLineAmount,
        bool hideZeroRows)
    {
        var byId = centres.ToDictionary(c => c.Id);
        var childrenByParent = new Dictionary<Guid, List<CostCentreInfo>>();
        var roots = new List<CostCentreInfo>();

        foreach (var centre in centres)
        {
            if (centre.ParentId is Guid parentId
                && parentId != centre.Id
                && byId.ContainsKey(parentId))
            {
                if (!childrenByParent.TryGetValue(parentId, out var list))
                    childrenByParent[parentId] = list = new List<CostCentreInfo>();
                list.Add(centre);
            }
            else
            {
                roots.Add(centre);
            }
        }

        SortCentres(roots);
        foreach (var list in childrenByParent.Values)
            SortCentres(list);

        var visited = new HashSet<Guid>();
        var activePath = new HashSet<Guid>();
        var rootNodes = new List<CostCentreSummaryNode>();
        var flatRows = new List<CostCentreSummaryRow>();

        foreach (var root in roots)
        {
            var built = BuildNode(
                root,
                level: 0,
                childrenByParent,
                directTotalsByCentre,
                visited,
                activePath,
                hideZeroRows);
            if (built is not null)
            {
                rootNodes.Add(built);
                Flatten(built, flatRows);
            }
        }

        // Guard against pure cycles where no member had an external root.
        if (visited.Count < centres.Count)
        {
            var cyclic = centres.First(c => !visited.Contains(c.Id));
            throw new InvalidOperationException(
                $"Cost centre hierarchy in category '{category.Name}' contains a cycle involving '{cyclic.Name}'.");
        }

        Int128 unallocDebit = 0;
        Int128 unallocCredit = 0;
        foreach (var line in eligibleLines.Values)
        {
            var allocated = allocatedByCategoryAndLine.GetValueOrDefault((category.Id, line.LineId));
            var remainder = (Int128)line.LineAmountMinor - allocated;
            if (remainder < 0)
                unallocDebit += -remainder;
            else if (remainder > 0)
                unallocCredit += remainder;
        }

        var unallocNet = totalLineAmount - categoryAllocatedTotals.Net;
        var unallocRow = new CostCentreSummaryRow(
            CostCentreId: null,
            CategoryId: category.Id,
            ParentId: null,
            Code: null,
            Name: UnallocatedName,
            Level: 0,
            IsGroup: false,
            IsActive: true,
            IsUnallocated: true,
            DebitMinor: checked((long)unallocDebit),
            CreditMinor: checked((long)unallocCredit),
            NetSignedMinor: checked((long)unallocNet));

        if (!hideZeroRows || !IsAllZero(unallocDebit, unallocCredit, unallocNet))
            flatRows.Add(unallocRow);

        return new CostCentreCategorySummary(
            category.Id,
            category.Name,
            category.IsActive,
            rootNodes,
            flatRows,
            unallocRow,
            checked((long)categoryAllocatedTotals.Debit),
            checked((long)categoryAllocatedTotals.Credit),
            checked((long)categoryAllocatedTotals.Net),
            checked((long)unallocNet),
            checked((long)totalLineAmount));
    }

    private static CostCentreSummaryNode? BuildNode(
        CostCentreInfo centre,
        int level,
        Dictionary<Guid, List<CostCentreInfo>> childrenByParent,
        Dictionary<Guid, Totals> directTotalsByCentre,
        HashSet<Guid> visited,
        HashSet<Guid> activePath,
        bool hideZeroRows)
    {
        if (!activePath.Add(centre.Id))
        {
            throw new InvalidOperationException(
                $"Cost centre hierarchy contains a cycle involving '{centre.Name}'.");
        }

        visited.Add(centre.Id);

        var rolled = directTotalsByCentre.GetValueOrDefault(centre.Id);
        var childNodes = new List<CostCentreSummaryNode>();

        if (childrenByParent.TryGetValue(centre.Id, out var children))
        {
            foreach (var child in children)
            {
                var childBuilt = BuildNode(
                    child,
                    level + 1,
                    childrenByParent,
                    directTotalsByCentre,
                    visited,
                    activePath,
                    hideZeroRows);
                if (childBuilt is null)
                    continue;

                rolled = rolled.AddTotals(
                    childBuilt.Row.DebitMinor,
                    childBuilt.Row.CreditMinor,
                    childBuilt.Row.NetSignedMinor);
                childNodes.Add(childBuilt);
            }
        }

        activePath.Remove(centre.Id);

        if (hideZeroRows && IsAllZero(rolled.Debit, rolled.Credit, rolled.Net) && childNodes.Count == 0)
            return null;

        var row = new CostCentreSummaryRow(
            CostCentreId: centre.Id,
            CategoryId: centre.CategoryId,
            ParentId: centre.ParentId,
            Code: centre.Code,
            Name: centre.Name,
            Level: level,
            IsGroup: centre.IsGroup,
            IsActive: centre.IsActive,
            IsUnallocated: false,
            DebitMinor: checked((long)rolled.Debit),
            CreditMinor: checked((long)rolled.Credit),
            NetSignedMinor: checked((long)rolled.Net));

        return new CostCentreSummaryNode(row, childNodes);
    }

    private static void Flatten(CostCentreSummaryNode node, List<CostCentreSummaryRow> target)
    {
        target.Add(node.Row);
        foreach (var child in node.Children)
            Flatten(child, target);
    }

    private static void SortCentres(List<CostCentreInfo> list)
    {
        list.Sort(static (a, b) =>
        {
            var byOrder = a.SortOrder.CompareTo(b.SortOrder);
            if (byOrder != 0) return byOrder;

            var aHasCode = a.Code is null ? 1 : 0;
            var bHasCode = b.Code is null ? 1 : 0;
            var byCodePresence = aHasCode.CompareTo(bHasCode);
            if (byCodePresence != 0) return byCodePresence;

            var byCode = StringComparer.OrdinalIgnoreCase.Compare(a.Code, b.Code);
            if (byCode != 0) return byCode;

            var byName = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            if (byName != 0) return byName;

            return a.Id.CompareTo(b.Id);
        });
    }

    private static bool IsAllZero(Int128 debit, Int128 credit, Int128 net)
        => debit == 0 && credit == 0 && net == 0;

    private readonly record struct Totals(Int128 Debit, Int128 Credit, Int128 Net)
    {
        public Totals Add(long amountMinor)
        {
            var debit = Debit;
            var credit = Credit;
            if (amountMinor < 0)
                debit += -(Int128)amountMinor;
            else if (amountMinor > 0)
                credit += amountMinor;
            return new Totals(debit, credit, Net + amountMinor);
        }

        public Totals AddTotals(long debitMinor, long creditMinor, long netSignedMinor)
            => new(Debit + debitMinor, Credit + creditMinor, Net + netSignedMinor);
    }
}
