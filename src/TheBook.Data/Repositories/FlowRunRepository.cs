using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace TheBook.Data;

/// <summary>
/// A posted flow run. The snapshot is the exact template definition used for the run,
/// so repeat-last keeps working after the template is edited or deactivated.
/// </summary>
public sealed record FlowRun(
    Guid Id,
    Guid TemplateId,
    string TemplateSnapshotJson,
    string InputsJson,
    DateTimeOffset CreatedAt);

public sealed class FlowRunRepository(BookSession session)
{
    public async Task InsertAsync(FlowRun run, SqliteTransaction tx, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(tx);

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO flow_runs (
                    id, template_id, template_snapshot_json, inputs_json, created_at)
                VALUES (@id, @templateId, @templateSnapshotJson, @inputsJson, @createdAt);
                """,
                new
                {
                    id = Key(run.Id),
                    templateId = Key(run.TemplateId),
                    templateSnapshotJson = run.TemplateSnapshotJson,
                    inputsJson = run.InputsJson,
                    createdAt = Timestamp(run.CreatedAt),
                },
                tx,
                cancellationToken: ct));

        if (affected == 0)
        {
            throw new InvalidOperationException($"The flow run {run.Id} could not be inserted.");
        }
    }

    public async Task<FlowRun?> GetLastForTemplateAsync(Guid templateId, CancellationToken ct = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<FlowRunRow>(
            new CommandDefinition(
                """
                SELECT id, template_id, template_snapshot_json, inputs_json, created_at
                FROM flow_runs
                WHERE template_id = @templateId
                ORDER BY created_at DESC, rowid DESC
                LIMIT 1;
                """,
                new { templateId = Key(templateId) },
                cancellationToken: ct));

        return row?.ToFlowRun();
    }

    private sealed record FlowRunRow(
        string id,
        string template_id,
        string template_snapshot_json,
        string inputs_json,
        string created_at)
    {
        public FlowRun ToFlowRun() => new(
            Guid.ParseExact(id, "N"),
            Guid.ParseExact(template_id, "N"),
            template_snapshot_json,
            inputs_json,
            DateTimeOffset.Parse(created_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static string Timestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
