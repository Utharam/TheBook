using Dapper;
using TheBook.Core.CostCentres;

namespace TheBook.Data.Tests;

public sealed class CostCentreRepositoryTests : BookTest
{
    [Fact]
    public async Task Categories_round_trip_update_and_deactivate()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);

        var inserted = await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "  Departments  ", IsActive: true, SortOrder: 2));
        Assert.True(inserted.Success, string.Join(" ", inserted.Errors));
        Assert.Equal("Departments", inserted.Value!.Name);

        var loaded = await repository.GetCategoryAsync(inserted.Value.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Departments", loaded!.Name);
        Assert.Equal(2, loaded.SortOrder);
        Assert.True(loaded.IsActive);

        var updated = await repository.UpdateCategoryAsync(
            loaded with { Name = "Divisions", SortOrder = 5, IsActive = false });
        Assert.True(updated.Success, string.Join(" ", updated.Errors));
        Assert.Equal("Divisions", updated.Value!.Name);
        Assert.Equal(5, updated.Value.SortOrder);
        Assert.False(updated.Value.IsActive);

        Assert.Empty(await repository.GetCategoriesAsync(includeInactive: false));
        var all = await repository.GetCategoriesAsync(includeInactive: true);
        Assert.Contains(all, category => category.Id == inserted.Value.Id);

        await repository.DeactivateCategoryAsync(inserted.Value.Id);
        Assert.False((await repository.GetCategoryAsync(inserted.Value.Id))!.IsActive);

        var timestamps = session.Connection.QuerySingle<(string created_at, string updated_at)>(
            "SELECT created_at, updated_at FROM cost_categories WHERE id = @id;",
            new { id = inserted.Value.Id.ToString("N") });
        Assert.True(DateTimeOffset.TryParse(timestamps.created_at, out _));
        Assert.True(DateTimeOffset.TryParse(timestamps.updated_at, out _));
    }

    [Fact]
    public async Task Category_validation_rejects_blank_and_case_insensitive_duplicate_names()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);
        var first = await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "Projects"));
        Assert.True(first.Success, string.Join(" ", first.Errors));

        var blank = await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "   "));
        Assert.False(blank.Success);
        Assert.Contains(blank.Errors, e => e.Contains("name is required", StringComparison.OrdinalIgnoreCase));

        var duplicate = await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "pRoJeCtS"));
        Assert.False(duplicate.Success);
        Assert.Contains(duplicate.Errors, e => e.Contains("already exists", StringComparison.OrdinalIgnoreCase));
        Assert.Single(await repository.GetCategoriesAsync(includeInactive: true));

        var second = await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "Clients"));
        Assert.True(second.Success, string.Join(" ", second.Errors));

        var renameDuplicate = await repository.UpdateCategoryAsync(
            second.Value! with { Name = "projects" });
        Assert.False(renameDuplicate.Success);
        Assert.Contains(renameDuplicate.Errors, e => e.Contains("already exists", StringComparison.OrdinalIgnoreCase));

        // Renaming only the casing of the same category is allowed (excludes itself).
        var recase = await repository.UpdateCategoryAsync(
            first.Value! with { Name = "PROJECTS" });
        Assert.True(recase.Success, string.Join(" ", recase.Errors));
        Assert.Equal("PROJECTS", recase.Value!.Name);

        var missing = await repository.UpdateCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "Missing"));
        Assert.False(missing.Success);
        Assert.Contains(missing.Errors, e => e.Contains("does not exist", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Ensure_primary_category_seeds_lazily_and_is_idempotent()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);

        Assert.Empty(await repository.GetCategoriesAsync());

        var first = await repository.EnsurePrimaryCategoryAsync();
        var second = await repository.EnsurePrimaryCategoryAsync();

        Assert.Equal(CostCentreRepository.PrimaryCategoryName, first.Name);
        Assert.True(first.IsActive);
        Assert.Equal(first.Id, second.Id);
        Assert.Single(await repository.GetCategoriesAsync());
    }

    [Fact]
    public async Task Ensure_primary_category_reactivates_deactivated_primary()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);
        var primary = await repository.EnsurePrimaryCategoryAsync();
        var centre = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), primary.Id, null, "North", "N"));
        Assert.True(centre.Success, string.Join(" ", centre.Errors));

        await repository.DeactivateCategoryAsync(primary.Id);
        Assert.False((await repository.GetCategoryAsync(primary.Id))!.IsActive);

        var reactivated = await repository.EnsurePrimaryCategoryAsync();

        Assert.Equal(primary.Id, reactivated.Id);
        Assert.True(reactivated.IsActive);
        Assert.True((await repository.GetCategoryAsync(primary.Id))!.IsActive);
        Assert.Contains(
            await repository.GetCentresAsync(),
            row => row.Id == centre.Value!.Id && row.IsActive);

        // The reactivated category accepts new centres again.
        var added = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), primary.Id, null, "South", "S"));
        Assert.True(added.Success, string.Join(" ", added.Errors));
    }

    [Fact]
    public async Task Centres_round_trip_hierarchy_update_and_deactivate()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);
        var category = (await repository.EnsurePrimaryCategoryAsync()).Id;

        var group = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, null, "Sales", "S", IsGroup: true, SortOrder: 1));
        Assert.True(group.Success, string.Join(" ", group.Errors));
        var leaf = await repository.InsertCentreAsync(
            new CostCentreInfo(
                Guid.NewGuid(), category, group.Value!.Id, "North", "S1",
                IsGroup: false, SortOrder: 2, Description: "Northern region"));
        Assert.True(leaf.Success, string.Join(" ", leaf.Errors));

        var loaded = await repository.GetCentreAsync(leaf.Value!.Id);
        Assert.NotNull(loaded);
        Assert.Equal(group.Value.Id, loaded!.ParentId);
        Assert.Equal("Northern region", loaded.Description);
        Assert.Equal("S1", loaded.Code);

        var updated = await repository.UpdateCentreAsync(
            loaded with { Name = "North Zone", Code = "N1", SortOrder = 9 });
        Assert.True(updated.Success, string.Join(" ", updated.Errors));
        Assert.Equal("North Zone", updated.Value!.Name);
        Assert.Equal("N1", updated.Value.Code);
        Assert.Equal(9, updated.Value.SortOrder);

        var byCategory = await repository.GetCentresAsync(categoryId: category);
        Assert.Equal(2, byCategory.Count);
        Assert.Equal(["Sales", "North Zone"], byCategory.Select(c => c.Name).ToList());

        await repository.DeactivateCentreAsync(loaded.Id);
        Assert.False((await repository.GetCentreAsync(loaded.Id))!.IsActive);
        Assert.Single(await repository.GetCentresAsync(includeInactive: false, categoryId: category));

        var refs = await repository.GetRefsAsync();
        Assert.False(refs[loaded.Id].IsActive);
        Assert.True(refs[group.Value.Id].IsGroup);
        Assert.Equal("North Zone", refs[loaded.Id].Name);

        var timestamps = session.Connection.QuerySingle<(string created_at, string updated_at)>(
            "SELECT created_at, updated_at FROM cost_centres WHERE id = @id;",
            new { id = loaded.Id.ToString("N") });
        Assert.True(DateTimeOffset.TryParse(timestamps.created_at, out _));
        Assert.True(DateTimeOffset.TryParse(timestamps.updated_at, out _));
    }

    [Fact]
    public async Task Centre_validation_rejects_blank_duplicate_and_bad_parents()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);
        var categoryA = (await repository.EnsurePrimaryCategoryAsync()).Id;
        var categoryB = (await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "Projects"))).Value!.Id;
        var group = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, null, "Regions", "R", IsGroup: true))).Value!;
        var leaf = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, group.Id, "North", "N"))).Value!;
        var otherCategory = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryB, null, "Project A", "P1"))).Value!;

        var blank = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, null, "  "));
        Assert.False(blank.Success);
        Assert.Contains(blank.Errors, e => e.Contains("name is required", StringComparison.OrdinalIgnoreCase));

        var duplicateName = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, null, "north"));
        Assert.False(duplicateName.Success);
        Assert.Contains(duplicateName.Errors, e => e.Contains("already exists", StringComparison.OrdinalIgnoreCase));

        var duplicateCode = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, null, "South", "n"));
        Assert.False(duplicateCode.Success);
        Assert.Contains(duplicateCode.Errors, e => e.Contains("code", StringComparison.OrdinalIgnoreCase));

        var sameNameOtherCategory = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryB, null, "North", "N"));
        Assert.True(sameNameOtherCategory.Success, string.Join(" ", sameNameOtherCategory.Errors));

        var missingParent = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, Guid.NewGuid(), "West"));
        Assert.False(missingParent.Success);
        Assert.Contains(missingParent.Errors, e => e.Contains("parent", StringComparison.OrdinalIgnoreCase));

        var crossCategoryParent = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryB, group.Id, "Cross"));
        Assert.False(crossCategoryParent.Success);
        Assert.Contains(crossCategoryParent.Errors, e => e.Contains("same category", StringComparison.OrdinalIgnoreCase));

        var leafParent = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, leaf.Id, "Child of leaf"));
        Assert.False(leafParent.Success);
        Assert.Contains(leafParent.Errors, e => e.Contains("must be a group", StringComparison.OrdinalIgnoreCase));

        var selfCandidateId = Guid.NewGuid();
        var selfParent = await repository.InsertCentreAsync(
            new CostCentreInfo(selfCandidateId, categoryA, selfCandidateId, "Self"));
        Assert.False(selfParent.Success);
        Assert.Contains(selfParent.Errors, e => e.Contains("own parent", StringComparison.OrdinalIgnoreCase));

        var subGroup = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryA, group.Id, "Field", "F", IsGroup: true))).Value!;
        var cycle = await repository.UpdateCentreAsync(group with { ParentId = subGroup.Id });
        Assert.False(cycle.Success);
        Assert.Contains(cycle.Errors, e => e.Contains("cycle", StringComparison.OrdinalIgnoreCase));

        var moveCategory = await repository.UpdateCentreAsync(leaf with { CategoryId = categoryB });
        Assert.False(moveCategory.Success);
        Assert.Contains(moveCategory.Errors, e => e.Contains("different category", StringComparison.OrdinalIgnoreCase));

        var groupToLeaf = await repository.UpdateCentreAsync(group with { IsGroup = false });
        Assert.False(groupToLeaf.Success);
        Assert.Contains(groupToLeaf.Errors, e => e.Contains("must remain a group", StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(otherCategory);
    }

    [Fact]
    public async Task Insert_centre_requires_existing_active_category()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);
        var category = await repository.EnsurePrimaryCategoryAsync();
        await repository.DeactivateCategoryAsync(category.Id);

        var underMissing = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), Guid.NewGuid(), null, "North"));
        Assert.False(underMissing.Success);
        Assert.Contains(underMissing.Errors, e => e.Contains("does not exist", StringComparison.OrdinalIgnoreCase));

        var underInactive = await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category.Id, null, "North"));
        Assert.False(underInactive.Success);
        Assert.Contains(underInactive.Errors, e => e.Contains("inactive", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Deactivating_missing_rows_throws_key_not_found()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => repository.DeactivateCategoryAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => repository.DeactivateCentreAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Updates_of_missing_centres_fail_without_writing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CostCentreRepository(session);
        var category = (await repository.EnsurePrimaryCategoryAsync()).Id;

        var result = await repository.UpdateCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, null, "Ghost"));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("does not exist", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(await repository.GetCentresAsync());
    }
}
