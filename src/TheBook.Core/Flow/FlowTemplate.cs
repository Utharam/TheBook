namespace TheBook.Core.Flow;

/// <summary>
/// A reusable posting flow: an ordered set of steps, each of which becomes one voucher.
/// Templates are stored as JSON snapshots; editing never rewrites past vouchers.
/// </summary>
public sealed record FlowTemplate(
    int Version,
    Guid Id,
    string Name,
    string Category,
    string? Description,
    IReadOnlyList<FlowVariable> Variables,
    IReadOnlyList<FlowStep> Steps,
    bool IsActive);
