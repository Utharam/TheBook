using System.Data;
using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core.CostCentres;

namespace TheBook.Data;

/// <summary>
/// Outcome of creating or updating a cost category or cost centre. Validation
/// failures are returned as errors instead of throwing; nothing is written when
/// <see cref="Success"/> is false.
/// </summary>
public sealed record CostCentreSaveResult<T>(bool Success, T? Value, IReadOnlyList<string> Errors)
    where T : class
{
    public static CostCentreSaveResult<T> Ok(T value) => new(true, value, []);

    public static CostCentreSaveResult<T> Fail(params string[] errors) => new(false, null, errors);

    public static CostCentreSaveResult<T> Fail(IReadOnlyList<string> errors) => new(false, null, errors);
}

/// <summary>
/// Reads and maintains the cost-category and cost-centre masters. Rows are never
/// hard-deleted: deactivation flips <c>is_active</c> (matching accounts), so
/// historical allocations and reports stay intact. Names are unique
/// case-insensitively (categories globally, centres within a category); optional
/// centre codes are unique case-insensitively within a category. Parents must be
/// groups in the same category and the hierarchy is kept acyclic.
/// </summary>
public sealed class CostCentreRepository(BookSession session)
{
    public const string PrimaryCategoryName = "Primary Cost Category";

    public async Task<IReadOnlyList<CostCategoryInfo>> GetCategoriesAsync(
        bool includeInactive = true,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var rows = await session.Connection.QueryAsync<CategoryRow>(
            new CommandDefinition(
                """
                SELECT id, name, is_active, sort_order, created_at, updated_at
                FROM cost_categories
                WHERE @includeInactive = 1 OR is_active = 1
                ORDER BY sort_order, name COLLATE NOCASE, id;
                """,
                new { includeInactive = includeInactive ? 1 : 0 },
                transaction: tx,
                cancellationToken: cancellationToken));

        return rows.Select(row => row.ToInfo()).ToList();
    }

    public async Task<CostCategoryInfo?> GetCategoryAsync(
        Guid id,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<CategoryRow>(
            new CommandDefinition(
                """
                SELECT id, name, is_active, sort_order, created_at, updated_at
                FROM cost_categories
                WHERE id = @id;
                """,
                new { id = Key(id) },
                transaction: tx,
                cancellationToken: cancellationToken));

        return row?.ToInfo();
    }

    public async Task<CostCentreSaveResult<CostCategoryInfo>> InsertCategoryAsync(
        CostCategoryInfo category,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(category);

        return await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var (normalized, errors) = await ValidateCategoryAsync(
                    transaction, existing: null, category, cancellationToken);
                if (errors.Count > 0)
                {
                    return CostCentreSaveResult<CostCategoryInfo>.Fail(errors);
                }

                var now = Timestamp();
                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        INSERT INTO cost_categories (
                            id, name, is_active, sort_order, created_at, updated_at)
                        VALUES (@id, @name, @isActive, @sortOrder, @now, @now);
                        """,
                        new
                        {
                            id = Key(normalized.Id),
                            name = normalized.Name,
                            isActive = ToInt(normalized.IsActive),
                            sortOrder = normalized.SortOrder,
                            now,
                        },
                        transaction,
                        cancellationToken: cancellationToken));

                return CostCentreSaveResult<CostCategoryInfo>.Ok(normalized);
            });
    }

    public async Task<CostCentreSaveResult<CostCategoryInfo>> UpdateCategoryAsync(
        CostCategoryInfo category,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(category);

        return await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var existing = await GetCategoryAsync(category.Id, transaction, cancellationToken);
                if (existing is null)
                {
                    return CostCentreSaveResult<CostCategoryInfo>.Fail(
                        $"The cost category {category.Id} does not exist.");
                }

                var (normalized, errors) = await ValidateCategoryAsync(
                    transaction, existing, category, cancellationToken);
                if (errors.Count > 0)
                {
                    return CostCentreSaveResult<CostCategoryInfo>.Fail(errors);
                }

                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        UPDATE cost_categories
                        SET name = @name,
                            is_active = @isActive,
                            sort_order = @sortOrder,
                            updated_at = @now
                        WHERE id = @id;
                        """,
                        new
                        {
                            id = Key(normalized.Id),
                            name = normalized.Name,
                            isActive = ToInt(normalized.IsActive),
                            sortOrder = normalized.SortOrder,
                            now = Timestamp(),
                        },
                        transaction,
                        cancellationToken: cancellationToken));

                return CostCentreSaveResult<CostCategoryInfo>.Ok(normalized);
            });
    }

    public async Task DeactivateCategoryAsync(
        Guid id,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var affected = await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        UPDATE cost_categories
                        SET is_active = 0, updated_at = @now
                        WHERE id = @id;
                        """,
                        new { id = Key(id), now = Timestamp() },
                        transaction,
                        cancellationToken: cancellationToken));

                if (affected == 0)
                {
                    throw new KeyNotFoundException($"The cost category {id} does not exist.");
                }

                return true;
            });
    }

    /// <summary>
    /// Returns the default "Primary Cost Category", inserting it on first use.
    /// Call this lazily (for example when cost centres are first enabled) so
    /// books that never use cost centres are not seeded.
    /// </summary>
    public async Task<CostCategoryInfo> EnsurePrimaryCategoryAsync(
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        return await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var existing = await session.Connection.QuerySingleOrDefaultAsync<CategoryRow>(
                    new CommandDefinition(
                        """
                        SELECT id, name, is_active, sort_order, created_at, updated_at
                        FROM cost_categories
                        WHERE name COLLATE NOCASE = @name COLLATE NOCASE
                        LIMIT 1;
                        """,
                        new { name = PrimaryCategoryName },
                        transaction,
                        cancellationToken: cancellationToken));
                if (existing is not null)
                {
                    if (existing.is_active == 0)
                    {
                        // Re-enabling Cost Centres after the primary category was
                        // deactivated must make it usable again without deleting
                        // any centres or allocations.
                        await session.Connection.ExecuteAsync(
                            new CommandDefinition(
                                """
                                UPDATE cost_categories
                                SET is_active = 1, updated_at = @now
                                WHERE id = @id;
                                """,
                                new { id = existing.id, now = Timestamp() },
                                transaction,
                                cancellationToken: cancellationToken));
                        return existing.ToInfo() with { IsActive = true };
                    }

                    return existing.ToInfo();
                }

                var now = Timestamp();
                var category = new CostCategoryInfo(Guid.NewGuid(), PrimaryCategoryName, IsActive: true, SortOrder: 0);
                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        INSERT INTO cost_categories (
                            id, name, is_active, sort_order, created_at, updated_at)
                        VALUES (@id, @name, 1, @sortOrder, @now, @now);
                        """,
                        new
                        {
                            id = Key(category.Id),
                            name = category.Name,
                            sortOrder = category.SortOrder,
                            now,
                        },
                        transaction,
                        cancellationToken: cancellationToken));

                return category;
            });
    }

    public async Task<IReadOnlyList<CostCentreInfo>> GetCentresAsync(
        bool includeInactive = true,
        Guid? categoryId = null,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var rows = await session.Connection.QueryAsync<CentreRow>(
            new CommandDefinition(
                """
                SELECT id, category_id, parent_id, code, name, is_group, is_active,
                       description, sort_order, created_at, updated_at
                FROM cost_centres
                WHERE (@includeInactive = 1 OR is_active = 1)
                  AND (@categoryId IS NULL OR category_id = @categoryId)
                ORDER BY category_id, sort_order,
                         CASE WHEN code IS NULL THEN 1 ELSE 0 END,
                         code COLLATE NOCASE, name COLLATE NOCASE, id;
                """,
                new
                {
                    includeInactive = includeInactive ? 1 : 0,
                    categoryId = NullKey(categoryId),
                },
                transaction: tx,
                cancellationToken: cancellationToken));

        return rows.Select(row => row.ToInfo()).ToList();
    }

    public async Task<CostCentreInfo?> GetCentreAsync(
        Guid id,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<CentreRow>(
            new CommandDefinition(
                """
                SELECT id, category_id, parent_id, code, name, is_group, is_active,
                       description, sort_order, created_at, updated_at
                FROM cost_centres
                WHERE id = @id;
                """,
                new { id = Key(id) },
                transaction: tx,
                cancellationToken: cancellationToken));

        return row?.ToInfo();
    }

    /// <summary>
    /// Loads every cost centre (active and inactive, groups and leaves) as the
    /// lightweight reference map used by <c>VoucherValidator</c>.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, CostCentreRef>> GetRefsAsync(
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var rows = await session.Connection.QueryAsync<CentreRefRow>(
            new CommandDefinition(
                """
                SELECT
                    c.id,
                    c.name,
                    c.is_group,
                    c.is_active AS centre_active,
                    cat.is_active AS category_active
                FROM cost_centres c
                INNER JOIN cost_categories cat ON cat.id = c.category_id;
                """,
                transaction: tx,
                cancellationToken: cancellationToken));

        return rows.ToDictionary(
            row => Guid.ParseExact(row.id, "N"),
            row => new CostCentreRef(
                Guid.ParseExact(row.id, "N"),
                row.centre_active == 1 && row.category_active == 1,
                row.is_group == 1,
                row.name));
    }

    public async Task<CostCentreSaveResult<CostCentreInfo>> InsertCentreAsync(
        CostCentreInfo centre,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(centre);

        return await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var (normalized, errors) = await ValidateCentreAsync(
                    transaction, existing: null, centre, cancellationToken);
                if (errors.Count > 0)
                {
                    return CostCentreSaveResult<CostCentreInfo>.Fail(errors);
                }

                var now = Timestamp();
                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        INSERT INTO cost_centres (
                            id, category_id, parent_id, code, name, is_group, is_active,
                            description, sort_order, created_at, updated_at)
                        VALUES (
                            @id, @categoryId, @parentId, @code, @name, @isGroup, @isActive,
                            @description, @sortOrder, @now, @now);
                        """,
                        new
                        {
                            id = Key(normalized.Id),
                            categoryId = Key(normalized.CategoryId),
                            parentId = NullKey(normalized.ParentId),
                            code = normalized.Code,
                            name = normalized.Name,
                            isGroup = ToInt(normalized.IsGroup),
                            isActive = ToInt(normalized.IsActive),
                            description = normalized.Description,
                            sortOrder = normalized.SortOrder,
                            now,
                        },
                        transaction,
                        cancellationToken: cancellationToken));

                return CostCentreSaveResult<CostCentreInfo>.Ok(normalized);
            });
    }

    public async Task<CostCentreSaveResult<CostCentreInfo>> UpdateCentreAsync(
        CostCentreInfo centre,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(centre);

        return await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var existing = await GetCentreAsync(centre.Id, transaction, cancellationToken);
                if (existing is null)
                {
                    return CostCentreSaveResult<CostCentreInfo>.Fail(
                        $"The cost centre {centre.Id} does not exist.");
                }

                var (normalized, errors) = await ValidateCentreAsync(
                    transaction, existing, centre, cancellationToken);
                if (errors.Count > 0)
                {
                    return CostCentreSaveResult<CostCentreInfo>.Fail(errors);
                }

                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        UPDATE cost_centres
                        SET parent_id = @parentId,
                            code = @code,
                            name = @name,
                            is_group = @isGroup,
                            is_active = @isActive,
                            description = @description,
                            sort_order = @sortOrder,
                            updated_at = @now
                        WHERE id = @id;
                        """,
                        new
                        {
                            id = Key(normalized.Id),
                            parentId = NullKey(normalized.ParentId),
                            code = normalized.Code,
                            name = normalized.Name,
                            isGroup = ToInt(normalized.IsGroup),
                            isActive = ToInt(normalized.IsActive),
                            description = normalized.Description,
                            sortOrder = normalized.SortOrder,
                            now = Timestamp(),
                        },
                        transaction,
                        cancellationToken: cancellationToken));

                return CostCentreSaveResult<CostCentreInfo>.Ok(normalized);
            });
    }

    public async Task DeactivateCentreAsync(
        Guid id,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        await InTransactionAsync(
            tx,
            cancellationToken,
            async transaction =>
            {
                var affected = await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        UPDATE cost_centres
                        SET is_active = 0, updated_at = @now
                        WHERE id = @id;
                        """,
                        new { id = Key(id), now = Timestamp() },
                        transaction,
                        cancellationToken: cancellationToken));

                if (affected == 0)
                {
                    throw new KeyNotFoundException($"The cost centre {id} does not exist.");
                }

                return true;
            });
    }

    private async Task<(CostCategoryInfo Normalized, List<string> Errors)> ValidateCategoryAsync(
        SqliteTransaction tx,
        CostCategoryInfo? existing,
        CostCategoryInfo category,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var name = category.Name?.Trim() ?? string.Empty;

        if (category.Id == Guid.Empty)
        {
            errors.Add("A cost category id is required.");
        }

        if (name.Length == 0)
        {
            errors.Add("A cost category name is required.");
        }

        if (errors.Count == 0)
        {
            var duplicate = await session.Connection.ExecuteScalarAsync<long>(
                new CommandDefinition(
                    """
                    SELECT COUNT(*) FROM cost_categories
                    WHERE name COLLATE NOCASE = @name COLLATE NOCASE
                      AND id <> @id;
                    """,
                    new { name, id = Key(category.Id) },
                    tx,
                    cancellationToken: cancellationToken));
            if (duplicate > 0)
            {
                errors.Add($"A cost category named '{name}' already exists.");
            }
        }

        return (category with { Name = name }, errors);
    }

    private async Task<(CostCentreInfo Normalized, List<string> Errors)> ValidateCentreAsync(
        SqliteTransaction tx,
        CostCentreInfo? existing,
        CostCentreInfo centre,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var name = centre.Name?.Trim() ?? string.Empty;
        var code = string.IsNullOrWhiteSpace(centre.Code) ? null : centre.Code.Trim();
        var description = string.IsNullOrWhiteSpace(centre.Description) ? null : centre.Description.Trim();
        var parentId = centre.ParentId == Guid.Empty ? null : centre.ParentId;
        var normalized = centre with
        {
            Name = name,
            Code = code,
            Description = description,
            ParentId = parentId,
        };

        if (centre.Id == Guid.Empty)
        {
            errors.Add("A cost centre id is required.");
        }

        if (centre.CategoryId == Guid.Empty)
        {
            errors.Add("A cost centre category is required.");
        }

        if (name.Length == 0)
        {
            errors.Add("A cost centre name is required.");
        }

        if (existing is not null && centre.CategoryId != existing.CategoryId)
        {
            errors.Add("A cost centre cannot be moved to a different category.");
        }

        if (existing is null && centre.CategoryId != Guid.Empty)
        {
            var categoryRow = await session.Connection.QuerySingleOrDefaultAsync<CategoryRow>(
                new CommandDefinition(
                    """
                    SELECT id, name, is_active, sort_order, created_at, updated_at
                    FROM cost_categories
                    WHERE id = @id;
                    """,
                    new { id = Key(centre.CategoryId) },
                    tx,
                    cancellationToken: cancellationToken));
            if (categoryRow is null)
            {
                errors.Add($"The cost category {centre.CategoryId} does not exist.");
            }
            else if (categoryRow.is_active == 0)
            {
                errors.Add($"The cost category '{categoryRow.name}' is inactive.");
            }
        }

        if (name.Length > 0 && centre.CategoryId != Guid.Empty)
        {
            var duplicateName = await session.Connection.ExecuteScalarAsync<long>(
                new CommandDefinition(
                    """
                    SELECT COUNT(*) FROM cost_centres
                    WHERE category_id = @categoryId
                      AND name COLLATE NOCASE = @name COLLATE NOCASE
                      AND id <> @id;
                    """,
                    new { categoryId = Key(centre.CategoryId), name, id = Key(centre.Id) },
                    tx,
                    cancellationToken: cancellationToken));
            if (duplicateName > 0)
            {
                errors.Add($"A cost centre named '{name}' already exists in this category.");
            }

            if (code is not null)
            {
                var duplicateCode = await session.Connection.ExecuteScalarAsync<long>(
                    new CommandDefinition(
                        """
                        SELECT COUNT(*) FROM cost_centres
                        WHERE category_id = @categoryId
                          AND code IS NOT NULL
                          AND code COLLATE NOCASE = @code COLLATE NOCASE
                          AND id <> @id;
                        """,
                        new { categoryId = Key(centre.CategoryId), code, id = Key(centre.Id) },
                        tx,
                        cancellationToken: cancellationToken));
                if (duplicateCode > 0)
                {
                    errors.Add($"Cost centre code '{code}' is already used in this category.");
                }
            }
        }

        if (parentId is { } requestedParentId)
        {
            if (requestedParentId == centre.Id)
            {
                errors.Add("A cost centre cannot be its own parent.");
            }
            else
            {
                var parent = await FindCentreAsync(tx, requestedParentId, cancellationToken);
                if (parent is null)
                {
                    errors.Add($"The parent cost centre {requestedParentId} does not exist.");
                }
                else if (parent.CategoryId != centre.CategoryId)
                {
                    errors.Add("A parent cost centre must belong to the same category.");
                }
                else if (!parent.IsGroup)
                {
                    errors.Add("A parent cost centre must be a group.");
                }
                else if (await CreatesCycleAsync(tx, centre.Id, requestedParentId, cancellationToken))
                {
                    errors.Add("The selected parent would create a cycle in the cost centre hierarchy.");
                }
            }
        }

        if (existing is not null)
        {
            if (existing.IsGroup && !centre.IsGroup)
            {
                var childCount = await session.Connection.ExecuteScalarAsync<long>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM cost_centres WHERE parent_id = @id;",
                        new { id = Key(centre.Id) },
                        tx,
                        cancellationToken: cancellationToken));
                if (childCount > 0)
                {
                    errors.Add("A cost centre with child cost centres must remain a group.");
                }
            }

            if (!existing.IsGroup && centre.IsGroup)
            {
                var allocationCount = await session.Connection.ExecuteScalarAsync<long>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM voucher_line_cost_allocations WHERE cost_centre_id = @id;",
                        new { id = Key(centre.Id) },
                        tx,
                        cancellationToken: cancellationToken));
                if (allocationCount > 0)
                {
                    errors.Add("A cost centre with posted allocations cannot be converted to a group.");
                }
            }
        }

        return (normalized, errors);
    }

    private async Task<bool> CreatesCycleAsync(
        SqliteTransaction tx,
        Guid centreId,
        Guid startParentId,
        CancellationToken cancellationToken)
    {
        var visited = new HashSet<Guid>();
        Guid? current = startParentId;
        while (current is { } currentId)
        {
            if (currentId == centreId)
            {
                return true;
            }

            if (!visited.Add(currentId))
            {
                return true;
            }

            var row = await session.Connection.QuerySingleOrDefaultAsync<CentreParentRow>(
                new CommandDefinition(
                    "SELECT id, parent_id FROM cost_centres WHERE id = @id;",
                    new { id = Key(currentId) },
                    tx,
                    cancellationToken: cancellationToken));
            current = row?.parent_id is { } parent
                ? Guid.ParseExact(parent, "N")
                : null;
        }

        return false;
    }

    private async Task<CostCentreInfo?> FindCentreAsync(
        SqliteTransaction tx,
        Guid id,
        CancellationToken cancellationToken)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<CentreRow>(
            new CommandDefinition(
                """
                SELECT id, category_id, parent_id, code, name, is_group, is_active,
                       description, sort_order, created_at, updated_at
                FROM cost_centres
                WHERE id = @id;
                """,
                new { id = Key(id) },
                tx,
                cancellationToken: cancellationToken));

        return row?.ToInfo();
    }

    private async Task<TResult> InTransactionAsync<TResult>(
        SqliteTransaction? tx,
        CancellationToken cancellationToken,
        Func<SqliteTransaction, Task<TResult>> action)
    {
        if (tx is not null)
        {
            return await action(tx);
        }

        await using var owned = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            var result = await action(owned);
            await owned.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            try
            {
                await owned.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; there is nothing left to undo.
            }

            throw;
        }
    }

    private sealed record CategoryRow(
        string id,
        string name,
        long is_active,
        long sort_order,
        string created_at,
        string updated_at)
    {
        public CostCategoryInfo ToInfo() => new(
            Guid.ParseExact(id, "N"),
            name,
            is_active == 1,
            (int)sort_order);
    }

    private sealed record CentreRow(
        string id,
        string category_id,
        string? parent_id,
        string? code,
        string name,
        long is_group,
        long is_active,
        string? description,
        long sort_order,
        string created_at,
        string updated_at)
    {
        public CostCentreInfo ToInfo() => new(
            Guid.ParseExact(id, "N"),
            Guid.ParseExact(category_id, "N"),
            parent_id is null ? null : Guid.ParseExact(parent_id, "N"),
            name,
            code,
            is_group == 1,
            is_active == 1,
            (int)sort_order,
            description);
    }

    private sealed record CentreRefRow(
        string id,
        string name,
        long is_group,
        long centre_active,
        long category_active);

    private sealed record CentreParentRow(string id, string? parent_id);

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static string? NullKey(Guid? id) =>
        id?.ToString("N", CultureInfo.InvariantCulture);

    private static long ToInt(bool value) => value ? 1 : 0;

    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
}
