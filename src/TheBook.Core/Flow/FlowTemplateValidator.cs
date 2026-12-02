using System.Text.RegularExpressions;

namespace TheBook.Core.Flow;

public sealed record FlowValidationResult(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

/// <summary>
/// Pure, UI-free validation of a flow template. Errors block saving; unknown narration
/// tokens are warnings only.
/// </summary>
public static partial class FlowTemplateValidator
{
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_-]*$")]
    private static partial Regex VariableKeyPattern();

    public static FlowValidationResult Validate(
        FlowTemplate template,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(settings);

        var errors = new List<string>();
        var warnings = new List<string>();

        var variables = new Dictionary<string, FlowVariable>(StringComparer.Ordinal);
        foreach (var variable in template.Variables ?? [])
        {
            if (string.IsNullOrEmpty(variable.Key))
            {
                errors.Add("A variable is missing a key.");
                continue;
            }

            if (!VariableKeyPattern().IsMatch(variable.Key))
                errors.Add($"Variable key '{variable.Key}' must match [A-Za-z][A-Za-z0-9_-]*.");

            if (!variables.TryAdd(variable.Key, variable))
                errors.Add($"Duplicate variable key '{variable.Key}'.");
        }

        var stepIndex = 0;
        foreach (var step in template.Steps ?? [])
        {
            stepIndex++;
            var stepLabel = $"Step {stepIndex}";

            if (!Enum.IsDefined(step.Type))
                errors.Add($"{stepLabel} has an unknown voucher type.");
            else if (step.Type == VoucherType.Opening)
                errors.Add($"{stepLabel} cannot post an Opening voucher; use the opening balance flow.");

            var dateKey = step.Date?.VariableKey;
            if (dateKey is null)
                errors.Add($"{stepLabel} has no date binding.");
            else if (!variables.TryGetValue(dateKey, out var dateVariable))
                errors.Add($"{stepLabel} uses undefined date variable '{dateKey}'.");
            else if (dateVariable.Type != FlowVariableType.Date)
                errors.Add($"{stepLabel} date binding '{dateKey}' is not a date variable.");
            else
                RequireVariable(dateVariable, stepLabel);

            WarnOnUnknownTokens(step.Narration, $"{stepLabel} narration");
            WarnOnUnknownTokens(step.Reference, $"{stepLabel} reference");

            var lines = step.Lines ?? [];
            if (lines.Count < 2)
                errors.Add($"{stepLabel} must have at least two legs.");

            var debits = 0;
            var credits = 0;
            var lineIndex = 0;
            foreach (var line in lines)
            {
                lineIndex++;
                var leg = $"{stepLabel} leg {lineIndex}";

                switch (line.Account)
                {
                    case null:
                        errors.Add($"{leg} has no account binding.");
                        break;
                    case { FixedAccountId: { } fixedAccountId }:
                        if (!accounts.TryGetValue(fixedAccountId, out var fixedAccount))
                            errors.Add($"{leg} fixed account does not exist.");
                        else
                        {
                            if (fixedAccount.IsGroup)
                                errors.Add($"{leg} fixed account is a group account.");
                            if (!fixedAccount.IsActive)
                                errors.Add($"{leg} fixed account is inactive.");
                        }
                        break;
                    case { VariableKey: { } accountKey }:
                        if (!variables.TryGetValue(accountKey, out var accountVariable))
                            errors.Add($"{leg} uses undefined account variable '{accountKey}'.");
                        else if (accountVariable.Type != FlowVariableType.Account)
                            errors.Add($"{leg} binding '{accountKey}' is not an account variable.");
                        else
                            RequireVariable(accountVariable, leg);
                        break;
                    default:
                        errors.Add($"{leg} has an invalid account binding.");
                        break;
                }

                switch (line.Amount)
                {
                    case null:
                        errors.Add($"{leg} has no amount binding.");
                        break;
                    case { FixedMinorUnits: { } fixedMinorUnits } when fixedMinorUnits <= 0:
                        errors.Add($"{leg} fixed amount must be positive.");
                        break;
                    case { FixedMinorUnits: not null }:
                        break;
                    case { VariableKey: { } moneyKey }:
                        if (!variables.TryGetValue(moneyKey, out var moneyVariable))
                            errors.Add($"{leg} uses undefined money variable '{moneyKey}'.");
                        else if (moneyVariable.Type != FlowVariableType.Money)
                            errors.Add($"{leg} binding '{moneyKey}' is not a money variable.");
                        else
                            RequireVariable(moneyVariable, leg);
                        break;
                    default:
                        errors.Add($"{leg} has an invalid amount binding.");
                        break;
                }

                switch (line.Side)
                {
                    case DebitCredit.Debit:
                        debits++;
                        break;
                    case DebitCredit.Credit:
                        credits++;
                        break;
                    default:
                        errors.Add($"{leg} has an unknown debit/credit side.");
                        break;
                }

                WarnOnUnknownTokens(line.Memo, $"{leg} memo");
            }

            if (lines.Count > 0)
            {
                if (debits == 0)
                    errors.Add($"{stepLabel} must have at least one debit leg.");
                if (credits == 0)
                    errors.Add($"{stepLabel} must have at least one credit leg.");
            }
        }

        return new FlowValidationResult(errors, warnings);

        void RequireVariable(FlowVariable variable, string usage)
        {
            // Account, date, and money variables used by legs are always required;
            // the required flag may only be relaxed for text used solely in narration.
            if (!variable.Required)
                errors.Add($"Variable '{variable.Key}' is used by {usage} and must be required.");
        }

        void WarnOnUnknownTokens(string? template, string usage)
        {
            if (string.IsNullOrEmpty(template))
                return;

            foreach (var token in NarrationTemplate.UnknownTokens(template, variables.Keys))
                warnings.Add($"{usage} uses unknown token '[{token}]'.");
        }
    }
}
