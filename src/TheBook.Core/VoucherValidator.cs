using System.Globalization;

namespace TheBook.Core;

public sealed record ValidationResult(bool IsValid, IReadOnlyList<string> Errors);

/// <summary>
/// Pure, UI-free validation of a voucher draft before it is persisted.
/// </summary>
public static class VoucherValidator
{
    // Same no-symbol convention as Money.Format, pinned to en-IN for Indian
    // grouping (e.g. 1,00,000.00) regardless of the host culture.
    private static readonly CultureInfo VarianceCulture = CultureInfo.GetCultureInfo("en-IN");

    public static ValidationResult Validate(
        VoucherDraft draft,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings,
        bool isOpening = false)
    {
        var errors = new List<string>();

        if (!Enum.IsDefined(draft.Type))
            errors.Add("Unknown voucher type.");

        if (draft.Lines.Count < 2)
            errors.Add("A voucher must have at least two lines.");

        Int128 sum = 0;
        for (var i = 0; i < draft.Lines.Count; i++)
        {
            var line = draft.Lines[i];
            if (line.AmountMinor == 0)
                errors.Add($"Line {i + 1} has a zero amount.");

            sum += line.AmountMinor;

            if (!accounts.TryGetValue(line.AccountId, out var account))
            {
                errors.Add($"Line {i + 1} references an unknown account.");
                continue;
            }

            if (account.IsGroup)
                errors.Add($"Line {i + 1} references a group account.");
            if (!account.IsActive)
                errors.Add($"Line {i + 1} references an inactive account.");
        }

        if (sum != 0)
            errors.Add(VarianceMessage(sum, settings.DecimalPlaces));

        if (isOpening && draft.Type != VoucherType.Opening)
            errors.Add("Opening validation requires a voucher of type Opening.");

        var effectiveIsOpening = isOpening || draft.Type == VoucherType.Opening;
        if (effectiveIsOpening)
        {
            var openingDate = settings.BooksStartDate.AddDays(-1);
            if (draft.Date != openingDate)
                errors.Add($"An opening voucher must be dated {openingDate:yyyy-MM-dd}, one day before the books start date.");
        }
        else if (draft.Date < settings.BooksStartDate)
        {
            errors.Add($"A non-opening voucher cannot be dated before the books start date {settings.BooksStartDate:yyyy-MM-dd}.");
        }

        return new ValidationResult(errors.Count == 0, errors);
    }

    /// <summary>
    /// Names the variance magnitude and the short side so the user knows what to fix.
    /// Negative signed minor units are debits; positive are credits.
    /// </summary>
    private static string VarianceMessage(Int128 sum, int decimalPlaces)
    {
        var magnitude = FormatMagnitude(sum < 0 ? -sum : sum, decimalPlaces);
        return sum < 0
            ? $"Credits are short by {magnitude} — add to a Credit line or reduce Debit."
            : $"Debits are short by {magnitude} — add to a Debit line or reduce Credit.";
    }

    /// <summary>
    /// Formats exact Int128 minor units with Indian grouping and the book's decimal
    /// scale, without a currency symbol (matching <see cref="Money.Format"/>).
    /// </summary>
    private static string FormatMagnitude(Int128 magnitude, int decimalPlaces)
    {
        var decimals = Math.Clamp(decimalPlaces, 0, 4);
        var scale = Pow10(decimals);
        var major = magnitude / scale;
        var fraction = magnitude % scale;
        var whole = major.ToString("N0", VarianceCulture);
        return decimals == 0
            ? whole
            : $"{whole}{VarianceCulture.NumberFormat.NumberDecimalSeparator}{fraction.ToString(new string('0', decimals), CultureInfo.InvariantCulture)}";
    }

    private static Int128 Pow10(int decimals)
    {
        var scale = 1;
        for (var i = 0; i < decimals; i++)
        {
            scale *= 10;
        }

        return scale;
    }
}
