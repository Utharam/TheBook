using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>
/// One step of a flow. A resolved step becomes exactly one voucher.
/// </summary>
public sealed record FlowStep(
    VoucherType Type,
    FlowDateBinding Date,
    string? Narration,
    string? Reference,
    IReadOnlyList<FlowLine> Lines);
