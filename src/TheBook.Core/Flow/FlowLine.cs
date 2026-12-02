using System.Text.Json.Serialization;
using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>
/// One leg of a flow step: an account, a side, and an amount.
/// The side, not the sign, determines debit or credit.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FlowLine(
    [property: JsonRequired] FlowAccountBinding Account,
    [property: JsonRequired] DebitCredit Side,
    [property: JsonRequired] FlowAmountBinding Amount,
    string? Memo);
