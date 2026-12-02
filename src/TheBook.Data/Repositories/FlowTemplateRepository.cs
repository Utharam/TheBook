using System.Globalization;
using Dapper;
using TheBook.Core.Flow;

namespace TheBook.Data;

/// <summary>
/// Stores flow templates as JSON definitions. The definition is the source of truth;
/// <c>is_active</c> is mirrored in a column so listings can filter without parsing JSON.
/// </summary>
public sealed class FlowTemplateRepository(BookSession session)
{
    public async Task SaveAsync(FlowTemplate template, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(template);

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO flow_templates (
                    id, name, category, description, definition_json, is_active,
                    created_at, updated_at)
                VALUES (
                    @id, @name, @category, @description, @definitionJson, @isActive,
                    @now, @now)
                ON CONFLICT(id) DO UPDATE SET
                    name = excluded.name,
                    category = excluded.category,
                    description = excluded.description,
                    definition_json = excluded.definition_json,
                    is_active = excluded.is_active,
                    updated_at = excluded.updated_at;
                """,
                new
                {
                    id = Key(template.Id),
                    name = template.Name,
                    category = template.Category,
                    description = template.Description,
                    definitionJson = FlowTemplateSerializer.Serialize(template),
                    isActive = ToInt(template.IsActive),
                    now = Timestamp(),
                },
                cancellationToken: ct));

        if (affected == 0)
        {
            throw new InvalidOperationException($"The flow template {template.Id} could not be saved.");
        }
    }

    public async Task<FlowTemplate?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<TemplateRow>(
            new CommandDefinition(
                """
                SELECT id, name, category, description, definition_json, is_active
                FROM flow_templates
                WHERE id = @id;
                """,
                new { id = Key(id) },
                cancellationToken: ct));

        return row?.ToTemplate();
    }

    public async Task<IReadOnlyList<FlowTemplate>> ListAsync(CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<TemplateRow>(
            new CommandDefinition(
                """
                SELECT id, name, category, description, definition_json, is_active
                FROM flow_templates
                ORDER BY name COLLATE NOCASE, id;
                """,
                cancellationToken: ct));

        return rows.Select(row => row.ToTemplate()).ToList();
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var template = await GetAsync(id, ct)
            ?? throw new KeyNotFoundException($"The flow template {id} does not exist.");

        // Rewriting the definition keeps the JSON snapshot and the is_active column
        // consistent for callers that read either one.
        await SaveAsync(template with { IsActive = false }, ct);
    }

    private sealed record TemplateRow(
        string id,
        string name,
        string category,
        string? description,
        string definition_json,
        long is_active)
    {
        public FlowTemplate ToTemplate()
        {
            var template = FlowTemplateSerializer.Deserialize(definition_json);
            return template with { IsActive = is_active == 1 };
        }
    }

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static long ToInt(bool value) => value ? 1 : 0;

    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
}
