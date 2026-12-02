namespace TheBook.Core.Flow;

public sealed record FlowResolutionResult(IReadOnlyList<VoucherDraft> Vouchers, IReadOnlyList<string> Errors);

/// <summary>
/// Turns a flow template plus typed inputs into balanced voucher drafts.
/// Returns errors instead of throwing for expected input problems; every resolved
/// draft is re-validated with <see cref="VoucherValidator"/>. No vouchers are
/// returned when any error occurs, so posting is all-or-nothing.
/// </summary>
public static class FlowResolver
{
    public static FlowResolutionResult Resolve(
        FlowTemplate template,
        FlowInputs inputs,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(settings);

        var errors = new List<string>();

        foreach (var variable in template.Variables ?? [])
        {
            if (!variable.Required)
                continue;

            var missing = variable.Type switch
            {
                FlowVariableType.Account => !inputs.Accounts.ContainsKey(variable.Key),
                FlowVariableType.Text => !inputs.Texts.ContainsKey(variable.Key),
                FlowVariableType.Date => !inputs.Dates.ContainsKey(variable.Key),
                FlowVariableType.Money => !inputs.MoneyMinor.ContainsKey(variable.Key),
                _ => false,
            };

            if (missing)
                errors.Add($"Missing {variable.Type.ToString().ToLowerInvariant()} input '{variable.Key}'.");
        }

        var constraints = new Dictionary<string, AccountConstraint?>(StringComparer.Ordinal);
        foreach (var variable in template.Variables ?? [])
        {
            if (variable.Type != FlowVariableType.Account)
                continue;
            if (!constraints.TryAdd(variable.Key, variable.AccountConstraint))
                errors.Add($"Duplicate account variable '{variable.Key}'.");
        }

        var drafts = new List<(int Step, VoucherDraft Draft)>();
        var stepIndex = 0;
        foreach (var step in template.Steps ?? [])
        {
            stepIndex++;
            var stepLabel = $"Step {stepIndex}";

            DateOnly date = default;
            var dateResolved = false;
            var dateKey = step.Date?.VariableKey;
            if (dateKey is null)
                errors.Add($"{stepLabel} has no date binding.");
            else if (!inputs.Dates.TryGetValue(dateKey, out date))
                errors.Add($"{stepLabel} has no date input '{dateKey}'.");
            else
                dateResolved = true;

            var lines = new List<VoucherLineDraft>();
            var lineIndex = 0;
            foreach (var line in step.Lines ?? [])
            {
                lineIndex++;
                var leg = $"{stepLabel} leg {lineIndex}";

                if (line.Side is not (DebitCredit.Debit or DebitCredit.Credit))
                {
                    errors.Add($"{leg} has an unknown debit/credit side.");
                    continue;
                }

                var accountId = ResolveAccount(line.Account, leg, constraints, inputs, accounts, errors);
                var amountMinor = ResolveAmount(line.Amount, leg, inputs, errors);

                if (accountId is { } id && amountMinor is { } amount)
                {
                    var signed = line.Side == DebitCredit.Debit ? -amount : amount;
                    lines.Add(new VoucherLineDraft(
                        id,
                        signed,
                        line.Memo is null ? null : NarrationTemplate.Render(line.Memo, inputs, accounts, settings)));
                }
            }

            if (dateResolved)
            {
                drafts.Add((stepIndex, new VoucherDraft(
                    step.Type,
                    date,
                    step.Narration is null ? null : NarrationTemplate.Render(step.Narration, inputs, accounts, settings),
                    step.Reference is null ? null : NarrationTemplate.Render(step.Reference, inputs, accounts, settings),
                    lines)));
            }
        }

        if (errors.Count > 0)
            return new FlowResolutionResult([], errors);

        foreach (var (step, draft) in drafts)
        {
            var validation = VoucherValidator.Validate(draft, accounts, settings);
            if (!validation.IsValid)
                errors.AddRange(validation.Errors.Select(e => $"Step {step}: {e}"));
        }

        if (errors.Count > 0)
            return new FlowResolutionResult([], errors);

        return new FlowResolutionResult(drafts.Select(d => d.Draft).ToArray(), []);
    }

    private static Guid? ResolveAccount(
        FlowAccountBinding? binding,
        string leg,
        IReadOnlyDictionary<string, AccountConstraint?> constraints,
        FlowInputs inputs,
        IReadOnlyDictionary<Guid, Account> accounts,
        List<string> errors)
    {
        if (binding is null)
        {
            errors.Add($"{leg} has no account binding.");
            return null;
        }

        if (binding.FixedAccountId is { } fixedAccountId)
            return CheckAccount(fixedAccountId, null, leg, accounts, errors);

        if (binding.VariableKey is { } key)
        {
            if (!inputs.Accounts.TryGetValue(key, out var accountId))
            {
                errors.Add($"{leg} has no account input '{key}'.");
                return null;
            }

            return CheckAccount(accountId, constraints.GetValueOrDefault(key), leg, accounts, errors);
        }

        errors.Add($"{leg} has an invalid account binding.");
        return null;
    }

    private static Guid? CheckAccount(
        Guid accountId,
        AccountConstraint? constraint,
        string leg,
        IReadOnlyDictionary<Guid, Account> accounts,
        List<string> errors)
    {
        if (!accounts.TryGetValue(accountId, out var account))
        {
            errors.Add($"{leg} references an unknown account.");
            return null;
        }

        if (account.IsGroup)
        {
            errors.Add($"{leg} references a group account.");
            return null;
        }

        if (!account.IsActive)
        {
            errors.Add($"{leg} references an inactive account.");
            return null;
        }

        var allowed = true;
        if (constraint is { } c)
        {
            if (c.AccountType is { } requiredType && account.Type != requiredType)
            {
                errors.Add($"{leg} account '{account.Name}' is not of type {requiredType}.");
                allowed = false;
            }

            if (c.ParentAccountId is { } parentId && !InSubtree(account, parentId, accounts))
            {
                errors.Add($"{leg} account '{account.Name}' is not under the required parent group.");
                allowed = false;
            }

            if (c.LeafOnly && HasChildren(account.Id, accounts))
            {
                errors.Add($"{leg} account '{account.Name}' must be a leaf account.");
                allowed = false;
            }

            // ActiveOnly adds nothing: a posting account must be active either way.
        }

        return allowed ? accountId : null;
    }

    private static bool InSubtree(Account account, Guid rootId, IReadOnlyDictionary<Guid, Account> accounts)
    {
        if (account.Id == rootId)
            return false;

        var seen = new HashSet<Guid>();
        var current = account;
        while (current.ParentId is { } parentId && accounts.TryGetValue(parentId, out var parent))
        {
            if (!seen.Add(parentId))
                return false;

            if (parentId == rootId)
                return true;

            current = parent;
        }

        return false;
    }

    private static bool HasChildren(Guid accountId, IReadOnlyDictionary<Guid, Account> accounts)
        => accounts.Values.Any(a => a.ParentId == accountId);

    private static long? ResolveAmount(
        FlowAmountBinding? binding,
        string leg,
        FlowInputs inputs,
        List<string> errors)
    {
        if (binding is null)
        {
            errors.Add($"{leg} has no amount binding.");
            return null;
        }

        if (binding.FixedMinorUnits is { } fixedMinorUnits)
        {
            if (fixedMinorUnits <= 0)
            {
                errors.Add($"{leg} fixed amount must be positive.");
                return null;
            }

            return fixedMinorUnits;
        }

        if (binding.VariableKey is { } key)
        {
            if (!inputs.MoneyMinor.TryGetValue(key, out var minorUnits))
            {
                errors.Add($"{leg} has no money input '{key}'.");
                return null;
            }

            if (minorUnits <= 0)
            {
                errors.Add($"{leg} money input '{key}' must be positive.");
                return null;
            }

            return minorUnits;
        }

        errors.Add($"{leg} has an invalid amount binding.");
        return null;
    }
}
