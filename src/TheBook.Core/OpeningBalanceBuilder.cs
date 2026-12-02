namespace TheBook.Core;

/// <summary>
/// One UI-facing opening balance entry; the side and positive amount become a signed draft line.
/// </summary>
public sealed record OpeningBalanceInput(Guid AccountId, DebitCredit Side, long AmountMinor);

public sealed record OpeningBalanceResult(
    bool IsBalanced,
    long DifferenceMinor,
    IReadOnlyList<string> Errors,
    VoucherDraft? Draft)
{
    /// <summary>Signed difference: negative means excess debits, positive means excess credits.</summary>
    public long SignedDifferenceMinor { get; init; }
}

/// <summary>
/// Pure construction of the opening voucher draft. It reports the absolute difference,
/// the signed difference (negative = excess debits), and never writes anything.
/// </summary>
public static class OpeningBalanceBuilder
{
    public static OpeningBalanceResult Build(
        IReadOnlyList<OpeningBalanceInput> inputs,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(settings);

        var errors = new List<string>();
        var lines = new List<VoucherLineDraft>();

        for (var i = 0; i < inputs.Count; i++)
        {
            var input = inputs[i];
            if (input.AmountMinor <= 0)
            {
                errors.Add($"Opening balance line {i + 1} must be a positive amount; the side selects debit or credit.");
                continue;
            }

            if (input.Side is not (DebitCredit.Debit or DebitCredit.Credit))
            {
                errors.Add($"Opening balance line {i + 1} has an unknown debit/credit side.");
                continue;
            }

            if (!accounts.TryGetValue(input.AccountId, out var account))
            {
                errors.Add($"Opening balance line {i + 1} references an unknown account.");
                continue;
            }

            if (account.IsGroup)
            {
                errors.Add($"Opening balance line {i + 1} references a group account.");
                continue;
            }

            if (!account.IsActive)
            {
                errors.Add($"Opening balance line {i + 1} references an inactive account.");
                continue;
            }

            lines.Add(VoucherDraftFactory.Line(input.AccountId, input.Side, input.AmountMinor));
        }

        if (lines.Count < 2)
            errors.Add("An opening voucher requires at least two posting lines.");

        Int128 sum = 0;
        foreach (var line in lines)
        {
            sum += line.AmountMinor;
        }

        long difference;
        if (sum > long.MaxValue)
        {
            difference = long.MaxValue;
        }
        else if (sum < long.MinValue)
        {
            difference = long.MinValue;
        }
        else
        {
            difference = (long)sum;
        }

        if (difference != 0)
        {
            var magnitude = difference < 0 ? -(Int128)difference : (Int128)difference;
            errors.Add(
                $"Opening balances do not balance; they are off by {magnitude} minor units.");
        }

        var isBalanced = errors.Count == 0 && difference == 0;
        var draft = isBalanced
            ? new VoucherDraft(
                VoucherType.Opening,
                settings.BooksStartDate.AddDays(-1),
                "Opening balances",
                null,
                lines)
            : null;

        // The UI-facing difference is an absolute magnitude; the signed value is
        // retained so the editor can say which side is heavier.
        var absolute = difference == long.MinValue ? long.MaxValue : Math.Abs(difference);
        return new OpeningBalanceResult(isBalanced, absolute, errors, draft)
        {
            SignedDifferenceMinor = difference,
        };
    }
}
