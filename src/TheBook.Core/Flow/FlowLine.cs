using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>
/// One leg of a flow step: an account, a side, and an amount.
/// The side, not the sign, determines debit or credit.
/// </summary>
public sealed record FlowLine(
    FlowAccountBinding Account,
    DebitCredit Side,
    FlowAmountBinding Amount,
    string? Memo);
