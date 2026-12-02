using System.Text.Json.Serialization;

namespace TheBook.Core.Flow;

/// <summary>
/// A reusable posting flow: an ordered set of steps, each of which becomes one voucher.
/// Templates are stored as JSON snapshots; editing never rewrites past vouchers.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FlowTemplate(
    [property: JsonRequired] int Version,
    [property: JsonRequired] Guid Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Category,
    string? Description,
    [property: JsonRequired] IReadOnlyList<FlowVariable> Variables,
    [property: JsonRequired] IReadOnlyList<FlowStep> Steps,
    [property: JsonRequired] bool IsActive);
