using System.Text.Json.Serialization;
using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>
/// One step of a flow. A resolved step becomes exactly one voucher.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FlowStep(
    [property: JsonRequired] VoucherType Type,
    [property: JsonRequired] FlowDateBinding Date,
    string? Narration,
    string? Reference,
    [property: JsonRequired] IReadOnlyList<FlowLine> Lines);
