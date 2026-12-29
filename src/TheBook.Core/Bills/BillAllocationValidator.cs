namespace TheBook.Core.Bills;

/// <summary>
/// Pure, UI-free validation of bill allocations attached to a single voucher line.
/// </summary>
/// <remarks>
/// Sign convention matches <see cref="BalanceSide"/> (negative = Debit, positive = Credit):
/// <list type="bullet">
///   <item>All forward-posting allocations on a line carry the same sign as the line so that
///   <c>SUM(alloc.AmountMinor) == lineAmountMinor</c> holds for single- and multi-allocation lines.</item>
///   <item><see cref="BillAllocationType.AgainstRef"/> must be opposite in sign to the referenced bill's
///   remaining open balance so it reduces the open balance toward zero without over-settlement.</item>
/// </list>
/// </remarks>
public static class BillAllocationValidator
{
    /// <summary>
    /// Validates <paramref name="allocations"/> for a forward-posted voucher line on
    /// <paramref name="accountId"/> with signed amount <paramref name="lineAmountMinor"/>.
    /// An empty allocation list is allowed.
    /// </summary>
    /// <param name="accountId">Account id of the voucher line.</param>
    /// <param name="lineAmountMinor">Signed line amount (negative = Dr, positive = Cr).</param>
    /// <param name="allocations">Proposed allocations for the line.</param>
    /// <param name="existingBills">Existing bills keyed by id with their current derived open balances.</param>
    /// <param name="existingBillNumbersForAccount">
    /// Optional additional bill numbers already used on this account (for example fully settled bills
    /// omitted from <paramref name="existingBills"/>), checked case-insensitively for <c>NewRef</c> uniqueness.
    /// </param>
    public static ValidationResult Validate(
        Guid accountId,
        long lineAmountMinor,
        IReadOnlyList<BillAllocationInput> allocations,
        IReadOnlyDictionary<Guid, BillRef> existingBills,
        IReadOnlySet<string>? existingBillNumbersForAccount = null)
    {
        ArgumentNullException.ThrowIfNull(allocations);
        ArgumentNullException.ThrowIfNull(existingBills);

        var errors = new List<string>();

        if (accountId == Guid.Empty)
            errors.Add("Account id must not be empty.");

        if (allocations.Count == 0)
            return new ValidationResult(errors.Count == 0, errors);

        if (lineAmountMinor == 0)
            errors.Add("Bill allocations cannot be attached to a zero-amount line.");

        var knownNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var existing in existingBills.Values)
        {
            if (existing.AccountId == accountId && !string.IsNullOrWhiteSpace(existing.BillNumber))
                knownNumbers.Add(existing.BillNumber.Trim());
        }

        if (existingBillNumbersForAccount is not null)
        {
            foreach (var number in existingBillNumbersForAccount)
            {
                if (!string.IsNullOrWhiteSpace(number))
                    knownNumbers.Add(number.Trim());
            }
        }

        var seenNewNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var runningOpenByBill = new Dictionary<Guid, Int128>();
        var lineSign = Sign(lineAmountMinor);
        Int128 sum = 0;

        for (var i = 0; i < allocations.Count; i++)
        {
            var index = i + 1;
            var alloc = allocations[i];
            sum += alloc.AmountMinor;

            if (!Enum.IsDefined(alloc.Type))
            {
                errors.Add($"Allocation {index} has an unknown bill allocation type.");
                continue;
            }

            if (alloc.AmountMinor == 0)
            {
                errors.Add($"Allocation {index} has a zero amount.");
            }
            else if (lineSign != 0 && Sign(alloc.AmountMinor) != lineSign)
            {
                errors.Add(
                    $"Allocation {index} ({BillAllocationTypeCodes.Code(alloc.Type)}) sign must match the line amount ({SideLabel(lineSign)} line cannot carry a {SideLabel(Sign(alloc.AmountMinor))} allocation).");
            }

            switch (alloc.Type)
            {
                case BillAllocationType.NewRef:
                    ValidateNewRef(index, alloc, knownNumbers, seenNewNumbers, errors);
                    break;

                case BillAllocationType.OnAccount:
                    ValidateOnAccount(index, alloc, errors);
                    break;

                case BillAllocationType.AgainstRef:
                    ValidateAgainstRef(index, accountId, alloc, existingBills, runningOpenByBill, errors);
                    break;
            }
        }

        if (lineAmountMinor != 0 && sum != lineAmountMinor)
        {
            var diff = (Int128)lineAmountMinor - sum;
            errors.Add(
                $"Bill allocations sum to {sum}, which does not equal the line amount {lineAmountMinor} (difference: {diff}).");
        }

        return new ValidationResult(errors.Count == 0, errors);
    }

    private static void ValidateNewRef(
        int index,
        BillAllocationInput alloc,
        HashSet<string> knownNumbers,
        HashSet<string> seenNewNumbers,
        List<string> errors)
    {
        if (alloc.BillId == Guid.Empty)
            errors.Add($"Allocation {index} (NewRef) must not use an empty bill id.");

        if (string.IsNullOrWhiteSpace(alloc.NewBillNumber))
        {
            errors.Add($"Allocation {index} (NewRef) requires a bill number.");
        }
        else
        {
            var trimmed = alloc.NewBillNumber.Trim();
            if (!seenNewNumbers.Add(trimmed))
                errors.Add($"Allocation {index} (NewRef) duplicates bill number '{trimmed}' in this voucher line.");
            else if (knownNumbers.Contains(trimmed))
                errors.Add($"Allocation {index} (NewRef) bill number '{trimmed}' already exists for this account.");
        }

        if (alloc.NewBillDate is null || alloc.NewBillDate == default)
        {
            errors.Add($"Allocation {index} (NewRef) requires a bill date.");
        }
        else if (alloc.NewDueDate is DateOnly due && due < alloc.NewBillDate.Value)
        {
            errors.Add(
                $"Allocation {index} (NewRef) due date {due:yyyy-MM-dd} cannot be earlier than bill date {alloc.NewBillDate.Value:yyyy-MM-dd}.");
        }
    }

    private static void ValidateOnAccount(int index, BillAllocationInput alloc, List<string> errors)
    {
        if (alloc.BillId is not null)
            errors.Add($"Allocation {index} (OnAccount) must have a null bill id.");

        if (!string.IsNullOrWhiteSpace(alloc.NewBillNumber))
            errors.Add($"Allocation {index} (OnAccount) must not specify a bill number.");
    }

    private static void ValidateAgainstRef(
        int index,
        Guid accountId,
        BillAllocationInput alloc,
        IReadOnlyDictionary<Guid, BillRef> existingBills,
        Dictionary<Guid, Int128> runningOpenByBill,
        List<string> errors)
    {
        if (alloc.BillId is not Guid billId || billId == Guid.Empty)
        {
            errors.Add($"Allocation {index} (AgainstRef) requires a valid bill id.");
            return;
        }

        if (!existingBills.TryGetValue(billId, out var bill))
        {
            errors.Add($"Allocation {index} (AgainstRef) references an unknown bill '{billId}'.");
            return;
        }

        if (bill.AccountId != accountId)
        {
            errors.Add($"Allocation {index} (AgainstRef) bill '{bill.BillNumber}' belongs to a different account.");
            return;
        }

        if (alloc.AmountMinor == 0)
            return;

        if (!runningOpenByBill.TryGetValue(billId, out var remainingOpen))
        {
            remainingOpen = bill.OpenBalanceMinor;
            runningOpenByBill[billId] = remainingOpen;
        }

        if (remainingOpen == 0)
        {
            errors.Add($"Allocation {index} (AgainstRef) bill '{bill.BillNumber}' is already fully settled (remaining open: 0).");
            return;
        }

        if (Sign(alloc.AmountMinor) == Sign(remainingOpen))
        {
            errors.Add(
                $"Allocation {index} (AgainstRef) for bill '{bill.BillNumber}' must be opposite sign to the bill's remaining open balance ({FormatSigned(remainingOpen)}).");
            return;
        }

        var allocMagnitude = Abs(alloc.AmountMinor);
        var openMagnitude = Abs(remainingOpen);
        if (allocMagnitude > openMagnitude)
        {
            errors.Add(
                $"Allocation {index} (AgainstRef) exceeds remaining open balance on bill '{bill.BillNumber}' (remaining open: {FormatSigned(remainingOpen)}, attempted: {alloc.AmountMinor}).");
            return;
        }

        runningOpenByBill[billId] = remainingOpen + alloc.AmountMinor;
    }

    private static int Sign(long value) => value < 0 ? -1 : value > 0 ? 1 : 0;

    private static int Sign(Int128 value) => value < 0 ? -1 : value > 0 ? 1 : 0;

    private static Int128 Abs(Int128 value) => value < 0 ? -value : value;

    private static string SideLabel(int sign) => sign < 0 ? "Dr" : "Cr";

    private static string FormatSigned(Int128 signedMinor)
        => signedMinor < 0 ? $"{-signedMinor} Dr"
        : signedMinor > 0 ? $"{signedMinor} Cr"
        : "0";
}
