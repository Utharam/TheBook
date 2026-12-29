using System.Globalization;
using TheBook.Core.Bills;
using TheBook.Core.CostCentres;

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

    /// <summary>
    /// Validates a voucher draft in the book's base currency. Foreign-currency lines
    /// also require <see cref="BookFeatures.FxEnabled"/> and complete, consistent FX
    /// metadata. The base amount is intentionally not recomputed from the foreign
    /// amount and rate: a bank-statement effective-rate override is allowed, and only
    /// the base-currency sum must balance. Lines carrying cost-centre allocations also
    /// require <see cref="BookFeatures.CostCentresEnabled"/> and a <paramref name="costCentres"/>
    /// reference map so the splits can be validated against the master data.
    /// Lines carrying bill allocations require <see cref="BookFeatures.BillByBillEnabled"/>
    /// on a bill-wise account and a <paramref name="billRefs"/> map (all existing bills,
    /// including settled ones) so the references can be validated. When the feature is
    /// enabled, every line on a bill-wise account must carry non-empty allocations that
    /// sum to the line amount.
    /// </summary>
    public static ValidationResult Validate(
        VoucherDraft draft,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings,
        bool isOpening = false,
        BookFeatures? features = null,
        IReadOnlyDictionary<Guid, CostCentreRef>? costCentres = null,
        IReadOnlyDictionary<Guid, BillRef>? billRefs = null)
    {
        var errors = new List<string>();
        var effectiveFeatures = features ?? BookFeatures.Default;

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

            ValidateCurrencyLine(i + 1, line, settings, effectiveFeatures, errors);
            ValidateCostCentreLine(i + 1, line, effectiveFeatures, costCentres, errors);

            sum += line.AmountMinor;

            if (!accounts.TryGetValue(line.AccountId, out var account))
            {
                errors.Add($"Line {i + 1} references an unknown account.");
                if (line.BillAllocations is { Count: > 0 }
                    && !effectiveFeatures.BillByBillEnabled)
                {
                    errors.Add(
                        $"Line {i + 1} carries bill allocations, but Bill-by-Bill is disabled for this book.");
                }

                continue;
            }

            if (account.IsGroup)
                errors.Add($"Line {i + 1} references a group account.");
            if (!account.IsActive)
                errors.Add($"Line {i + 1} references an inactive account.");

            ValidateBillLine(i + 1, line, account, effectiveFeatures, billRefs, errors);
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

    private static void ValidateCurrencyLine(
        int lineNumber,
        VoucherLineDraft line,
        BookSettings settings,
        BookFeatures features,
        List<string> errors)
    {
        var currencyCode = line.CurrencyCode;
        var isBaseCurrency = string.IsNullOrEmpty(currencyCode)
            || string.Equals(currencyCode, settings.Currency, StringComparison.OrdinalIgnoreCase);

        if (isBaseCurrency)
        {
            if (line.FxRate is not null || line.FxAmountMinor is not null || line.FxScale is not null)
            {
                errors.Add(
                    $"Line {lineNumber} is in the base currency and cannot carry an FX rate, amount, or scale.");
            }

            return;
        }

        if (!features.FxEnabled)
        {
            errors.Add(
                $"Line {lineNumber} uses foreign currency {currencyCode}, but Forex is disabled for this book.");
        }

        if (!IsThreeUppercaseAsciiLetters(currencyCode!))
        {
            errors.Add($"Line {lineNumber} currency code must be three uppercase ASCII letters.");
        }

        if (line.FxAmountMinor is null)
        {
            errors.Add($"Line {lineNumber} foreign-currency line requires an FX amount.");
        }
        else if (line.FxAmountMinor.Value == 0)
        {
            errors.Add($"Line {lineNumber} FX amount cannot be zero.");
        }
        else if (line.AmountMinor == 0
                 || (line.FxAmountMinor.Value < 0) != (line.AmountMinor < 0))
        {
            errors.Add($"Line {lineNumber} FX amount must have the same sign as the base amount.");
        }

        if (line.FxScale is null)
        {
            errors.Add($"Line {lineNumber} foreign-currency line requires an FX scale.");
        }
        else if (line.FxScale.Value is < FxConversion.MinScale or > FxConversion.MaxScale)
        {
            errors.Add($"Line {lineNumber} FX scale must be between 0 and 4.");
        }

        if (line.FxRate is null)
        {
            errors.Add(
                $"Line {lineNumber} foreign-currency line requires a positive decimal FX rate in invariant format.");
        }
        else if (!FxConversion.TryParseRate(line.FxRate, out _))
        {
            errors.Add($"Line {lineNumber} FX rate must be a positive decimal number in invariant format.");
        }
    }

    private static void ValidateCostCentreLine(
        int lineNumber,
        VoucherLineDraft line,
        BookFeatures features,
        IReadOnlyDictionary<Guid, CostCentreRef>? costCentres,
        List<string> errors)
    {
        if (line.CostAllocations is not { Count: > 0 } allocations)
        {
            return;
        }

        if (!features.CostCentresEnabled)
        {
            errors.Add(
                $"Line {lineNumber} carries cost centre allocations, but Cost Centres are disabled for this book.");
            return;
        }

        if (costCentres is null)
        {
            errors.Add(
                $"Line {lineNumber} carries cost centre allocations, but cost centre reference data is required for validation.");
            return;
        }

        var validation = CostCentreAllocationValidator.Validate(line.AmountMinor, allocations, costCentres);
        foreach (var error in validation.Errors)
        {
            errors.Add($"Line {lineNumber}: {error}");
        }
    }

    private static void ValidateBillLine(
        int lineNumber,
        VoucherLineDraft line,
        Account account,
        BookFeatures features,
        IReadOnlyDictionary<Guid, BillRef>? billRefs,
        List<string> errors)
    {
        var allocations = line.BillAllocations;
        if (allocations is { Count: > 0 })
        {
            if (!features.BillByBillEnabled)
            {
                errors.Add(
                    $"Line {lineNumber} carries bill allocations, but Bill-by-Bill is disabled for this book.");
                return;
            }

            if (!account.IsBillWise)
            {
                errors.Add(
                    $"Line {lineNumber} carries bill allocations, but account '{account.Name}' is not bill-wise.");
                return;
            }

            if (billRefs is null)
            {
                errors.Add(
                    $"Line {lineNumber} carries bill allocations, but bill reference data is required for validation.");
                return;
            }

            var validation = BillAllocationValidator.Validate(
                account.Id,
                line.AmountMinor,
                allocations,
                billRefs);
            foreach (var error in validation.Errors)
            {
                errors.Add($"Line {lineNumber}: {error}");
            }

            return;
        }

        if (features.BillByBillEnabled && account.IsBillWise)
        {
            errors.Add(
                $"Line {lineNumber} is on the bill-wise account '{account.Name}' and requires bill allocations.");
        }
    }

    private static bool IsThreeUppercaseAsciiLetters(string code)
    {
        if (code.Length != 3)
        {
            return false;
        }

        foreach (var character in code)
        {
            if (character is < 'A' or > 'Z')
            {
                return false;
            }
        }

        return true;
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
