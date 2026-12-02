using System.Globalization;
using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>One resolved preview voucher with natural Dr/Cr totals.</summary>
public sealed record FlowPreviewStep(
    int StepNumber,
    VoucherDraft Draft,
    long DebitMinor,
    long CreditMinor)
{
    public long DifferenceMinor => DebitMinor - CreditMinor;

    public bool IsBalanced => DifferenceMinor == 0;
}

/// <summary>
/// The designer's sample-value preview. It resolves the template with
/// representative inputs (the first account satisfying each account variable,
/// the books start date, and a positive one-unit money value). Structural
/// validation errors and resolver errors are returned; unknown narration
/// tokens remain warnings.
/// </summary>
public sealed record FlowPreview(
    IReadOnlyList<FlowPreviewStep> Steps,
    FlowInputs SampleInputs,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings)
{
    public bool IsBalanced =>
        Errors.Count == 0 &&
        Steps.Count > 0 &&
        Steps.All(step => step.IsBalanced);

    public long DebitTotalMinor => Steps.Sum(step => step.DebitMinor);

    public long CreditTotalMinor => Steps.Sum(step => step.CreditMinor);

    public static FlowPreview Build(
        FlowTemplate template,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(settings);

        var validation = FlowTemplateValidator.Validate(template, accounts, settings);
        var inputs = BuildSampleInputs(template, accounts, settings);
        var resolution = FlowResolver.Resolve(template, inputs, accounts, settings);

        var steps = resolution.Vouchers
            .Select((draft, index) =>
            {
                var totals = VoucherDraftFactory.Totals(draft.Lines);
                return new FlowPreviewStep(index + 1, draft, totals.DebitMinor, totals.CreditMinor);
            })
            .ToList();

        var errors = validation.Errors
            .Concat(resolution.Errors)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var warnings = validation.Warnings
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (errors.Count == 0 && steps.Count > 0 && steps.Any(step => !step.IsBalanced))
        {
            warnings.Add("Sample values do not balance; posting will be blocked until the real inputs balance.");
        }

        return new FlowPreview(steps, inputs, errors, warnings);
    }

    /// <summary>
    /// Representative values for every variable. Missing account matches are
    /// left out so the resolver reports the exact variable that needs attention.
    /// </summary>
    public static FlowInputs BuildSampleInputs(
        FlowTemplate template,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(settings);

        var accountInputs = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var textInputs = new Dictionary<string, string>(StringComparer.Ordinal);
        var dateInputs = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var moneyInputs = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var variable in template.Variables ?? [])
        {
            if (string.IsNullOrWhiteSpace(variable.Key))
                continue;

            switch (variable.Type)
            {
                case FlowVariableType.Account:
                    var account = accounts.Values
                        .Where(candidate => AccountConstraintRules.Satisfies(
                            candidate, variable.AccountConstraint, accounts))
                        .OrderBy(candidate => candidate.Code, StringComparer.Ordinal)
                        .FirstOrDefault();
                    if (account is not null)
                        accountInputs[variable.Key] = account.Id;
                    break;

                case FlowVariableType.Text:
                    textInputs[variable.Key] = string.IsNullOrWhiteSpace(variable.DefaultValue)
                        ? (string.IsNullOrWhiteSpace(variable.Label) ? variable.Key : variable.Label)
                        : variable.DefaultValue;
                    break;

                case FlowVariableType.Date:
                    dateInputs[variable.Key] =
                        DateOnly.TryParseExact(
                            variable.DefaultValue,
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var date) &&
                        date >= settings.BooksStartDate
                            ? date
                            : settings.BooksStartDate;
                    break;

                case FlowVariableType.Money:
                    if (!OpeningBalanceAmount.TryParseMinor(
                            variable.DefaultValue,
                            settings.DecimalPlaces,
                            CultureInfo.InvariantCulture,
                            out var minor) ||
                        minor <= 0)
                    {
                        minor = 1;
                        for (var i = 0; i < settings.DecimalPlaces; i++)
                            minor *= 10;
                    }

                    moneyInputs[variable.Key] = minor;
                    break;
            }
        }

        return new FlowInputs(accountInputs, textInputs, dateInputs, moneyInputs);
    }
}
