namespace TheBook.Data.Audit;

/// <summary>
/// Stable event type codes stored in <c>audit_events.event_type</c>. Never rename
/// a stored code; add new constants for new events.
/// </summary>
public static class AuditEventTypes
{
    public const string VoucherPosted = "voucher_posted";
    public const string OpeningPosted = "opening_posted";
    public const string VoucherReversed = "voucher_reversed";
    public const string FlowPosted = "flow_posted";
    public const string AuditNoteAdded = "audit_note_added";
    public const string FeatureToggled = "feature_toggled";
}

/// <summary>
/// Stable entity type codes stored in <c>audit_events.entity_type</c>. Entity ids
/// are GUIDs in the same N format used by the ledger tables.
/// </summary>
public static class AuditEntityTypes
{
    public const string Voucher = "voucher";
    public const string FlowRun = "flow_run";
    public const string AuditNote = "audit_note";
    public const string BookFeatures = "book_features";
}
