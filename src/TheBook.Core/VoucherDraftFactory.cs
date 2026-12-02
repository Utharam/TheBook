namespace TheBook.Core;

/// <summary>
/// Natural Dr/Cr magnitudes for a set of signed draft lines: debits are the
/// absolute sum of negative amounts, credits the sum of positive amounts.
/// </summary>
public sealed record VoucherTotals(long DebitMinor, long CreditMinor)
{
    /// <summary>Positive when debits exceed credits, negative when credits exceed debits.</summary>
    public long DifferenceMinor => DebitMinor - CreditMinor;
}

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

    public static VoucherTotals Totals(IReadOnlyList<VoucherLineDraft> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        long debit = 0;
        long credit = 0;
        foreach (var line in lines)
        {
            if (line.AmountMinor < 0)
            {
                debit = checked(debit - line.AmountMinor);
            }
            else
            {
                credit = checked(credit + line.AmountMinor);
            }
        }

        return new VoucherTotals(debit, credit);
    }
}
