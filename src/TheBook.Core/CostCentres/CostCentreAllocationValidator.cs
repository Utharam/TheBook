namespace TheBook.Core.CostCentres;

/// <summary>
/// Pure, UI-free validation of cost-centre allocations attached to a single voucher line.
/// Amounts use the repository-wide sign convention (negative = Debit, positive = Credit)
/// and are summed with <see cref="Int128"/> to prevent overflow.
/// </summary>
public static class CostCentreAllocationValidator
{
    /// <summary>
    /// Validates <paramref name="allocations"/> against <paramref name="lineAmountMinor"/>
    /// and the known <paramref name="costCentres"/>.
    /// An empty allocation list is valid (representing an unallocated line).
    /// </summary>
    public static ValidationResult Validate(
        long lineAmountMinor,
        IReadOnlyList<CostCentreAllocationInput> allocations,
        IReadOnlyDictionary<Guid, CostCentreRef> costCentres)
    {
        ArgumentNullException.ThrowIfNull(allocations);
        ArgumentNullException.ThrowIfNull(costCentres);

        if (allocations.Count == 0)
            return new ValidationResult(true, Array.Empty<string>());

        var errors = new List<string>();

        if (lineAmountMinor == 0)
            errors.Add("Cost centre allocations cannot be attached to a zero-amount line.");

        var seenIds = new HashSet<Guid>();
        var lineSign = Sign(lineAmountMinor);
        Int128 sum = 0;

        for (var i = 0; i < allocations.Count; i++)
        {
            var index = i + 1;
            var alloc = allocations[i];
            sum += alloc.AmountMinor;

            if (alloc.CostCentreId == Guid.Empty)
            {
                errors.Add($"Allocation {index} has an empty cost centre id.");
            }
            else if (!seenIds.Add(alloc.CostCentreId))
            {
                errors.Add($"Allocation {index} duplicates cost centre '{FormatCentreLabel(alloc.CostCentreId, costCentres)}'.");
            }
            else if (!costCentres.TryGetValue(alloc.CostCentreId, out var centre))
            {
                errors.Add($"Allocation {index} references an unknown cost centre '{alloc.CostCentreId}'.");
            }
            else
            {
                var label = FormatLabel(centre);
                if (centre.IsGroup)
                    errors.Add($"Allocation {index} references group cost centre '{label}'; only leaf cost centres can receive allocations.");
                if (!centre.IsActive)
                    errors.Add($"Allocation {index} references inactive cost centre '{label}'.");
            }

            if (alloc.AmountMinor == 0)
            {
                errors.Add($"Allocation {index} has a zero amount.");
            }
            else if (lineSign != 0 && Sign(alloc.AmountMinor) != lineSign)
            {
                errors.Add(
                    $"Allocation {index} sign must match the line amount ({SideLabel(lineSign)} line cannot carry a {SideLabel(Sign(alloc.AmountMinor))} allocation).");
            }
        }

        if (lineAmountMinor != 0 && sum != lineAmountMinor)
        {
            var diff = (Int128)lineAmountMinor - sum;
            errors.Add(
                $"Cost centre allocations sum to {sum}, which does not equal the line amount {lineAmountMinor} (difference: {diff}).");
        }

        return new ValidationResult(errors.Count == 0, errors);
    }

    private static int Sign(long value) => value < 0 ? -1 : value > 0 ? 1 : 0;

    private static string SideLabel(int sign) => sign < 0 ? "Dr" : "Cr";

    private static string FormatCentreLabel(Guid id, IReadOnlyDictionary<Guid, CostCentreRef> costCentres)
        => costCentres.TryGetValue(id, out var centre) ? FormatLabel(centre) : id.ToString();

    private static string FormatLabel(CostCentreRef centre)
        => string.IsNullOrWhiteSpace(centre.Name) ? centre.Id.ToString() : centre.Name;
}
