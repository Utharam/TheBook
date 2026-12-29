using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace TheBook.Data.Audit;

/// <summary>
/// Append-only persistence for <c>audit_events</c>. Events can be written with
/// the caller's transaction (for example inside a voucher posting transaction) so
/// they commit or roll back with the change they describe.
/// </summary>
public sealed class AuditEventRepository(BookSession session)
{
    /// <summary>
    /// Creates and appends a new event, returning the stored event.
    /// </summary>
    public async Task<AuditEvent> AppendAsync(
        string eventType,
        string entityType,
        string? entityId,
        string summary,
        string? detailsJson = null,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);

        var auditEvent = new AuditEvent(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            eventType,
            entityType,
            entityId,
            summary,
            detailsJson);
        await AppendAsync(auditEvent, tx, ct);
        return auditEvent;
    }

    /// <summary>
    /// Appends an already constructed event. Used when the caller owns the event id
    /// or timestamp; the event is written exactly as supplied.
    /// </summary>
    public async Task AppendAsync(
        AuditEvent auditEvent,
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        ArgumentException.ThrowIfNullOrWhiteSpace(auditEvent.EventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(auditEvent.EntityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(auditEvent.Summary);
        if (auditEvent.Id == Guid.Empty)
        {
            throw new ArgumentException("Audit event id must not be empty.", nameof(auditEvent));
        }

        if (auditEvent.OccurredAt == default)
        {
            throw new ArgumentException("Audit event occurred time is required.", nameof(auditEvent));
        }

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO audit_events (
                    id, occurred_at, event_type, entity_type, entity_id, summary, details_json)
                VALUES (
                    @id, @occurredAt, @eventType, @entityType, @entityId, @summary, @detailsJson);
                """,
                new
                {
                    id = Key(auditEvent.Id),
                    occurredAt = Timestamp(auditEvent.OccurredAt),
                    eventType = auditEvent.EventType,
                    entityType = auditEvent.EntityType,
                    entityId = auditEvent.EntityId,
                    summary = auditEvent.Summary,
                    detailsJson = auditEvent.DetailsJson,
                },
                tx,
                cancellationToken: ct));

        if (affected == 0)
        {
            throw new InvalidOperationException($"The audit event {auditEvent.Id} could not be inserted.");
        }
    }

    public async Task<AuditEvent?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<EventRow>(
            new CommandDefinition(
                """
                SELECT id, occurred_at, event_type, entity_type, entity_id, summary, details_json
                FROM audit_events
                WHERE id = @id;
                """,
                new { id = Key(id) },
                cancellationToken: ct));

        return row?.ToEvent();
    }

    /// <summary>
    /// Returns the most recent events, newest first, ordered by occurrence time and
    /// insertion order. A non-positive limit returns an empty list.
    /// </summary>
    public async Task<IReadOnlyList<AuditEvent>> GetRecentAsync(
        int limit = 50,
        CancellationToken ct = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        var rows = await session.Connection.QueryAsync<EventRow>(
            new CommandDefinition(
                """
                SELECT id, occurred_at, event_type, entity_type, entity_id, summary, details_json
                FROM audit_events
                ORDER BY occurred_at DESC, rowid DESC
                LIMIT @limit;
                """,
                new { limit },
                cancellationToken: ct));

        return rows.Select(row => row.ToEvent()).ToList();
    }

    /// <summary>
    /// Returns every event for one entity, oldest first.
    /// </summary>
    public async Task<IReadOnlyList<AuditEvent>> GetForEntityAsync(
        string entityType,
        string entityId,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

        var rows = await session.Connection.QueryAsync<EventRow>(
            new CommandDefinition(
                """
                SELECT id, occurred_at, event_type, entity_type, entity_id, summary, details_json
                FROM audit_events
                WHERE entity_type = @entityType AND entity_id = @entityId
                ORDER BY occurred_at ASC, rowid ASC;
                """,
                new { entityType, entityId },
                cancellationToken: ct));

        return rows.Select(row => row.ToEvent()).ToList();
    }

    /// <summary>
    /// Returns every event for one entity, addressed by its GUID in N format.
    /// </summary>
    public Task<IReadOnlyList<AuditEvent>> GetForEntityAsync(
        string entityType,
        Guid entityId,
        CancellationToken ct = default) =>
        GetForEntityAsync(entityType, Key(entityId), ct);

    private sealed record EventRow(
        string id,
        string occurred_at,
        string event_type,
        string entity_type,
        string? entity_id,
        string summary,
        string? details_json)
    {
        public AuditEvent ToEvent() => new(
            Guid.ParseExact(id, "N"),
            DateTimeOffset.Parse(occurred_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            event_type,
            entity_type,
            entity_id,
            summary,
            details_json);
    }

    private static string Key(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    private static string Timestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
