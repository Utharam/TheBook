namespace TheBook.Data.Audit;

/// <summary>
/// One immutable entry in the book's append-only audit event log.
/// </summary>
public sealed record AuditEvent(
    Guid Id,
    DateTimeOffset OccurredAt,
    string EventType,
    string EntityType,
    string? EntityId,
    string Summary,
    string? DetailsJson);
