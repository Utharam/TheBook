namespace TheBook.Core;

/// <summary>
/// Converts a UI-facing debit/credit entry into the signed representation used by the ledger.
/// </summary>
public static class VoucherDraftFactory
{
    public static VoucherLineDraft Line(Guid accountId, DebitCredit side, long positiveAmountMinor, string? memo = null)
    {
        if (positiveAmountMinor <= 0)
            throw new ArgumentOutOfRangeException(nameof(positiveAmountMinor), positiveAmountMinor,
                "Amount must be positive; the side is supplied separately.");

        var amount = side switch
        {
            DebitCredit.Debit => -positiveAmountMinor,
            DebitCredit.Credit => positiveAmountMinor,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Unknown debit/credit side.")
        };

        return new VoucherLineDraft(accountId, amount, memo);
    }
}
