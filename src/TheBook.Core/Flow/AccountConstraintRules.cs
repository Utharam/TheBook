using TheBook.Core;

namespace TheBook.Core.Flow;

/// <summary>
/// Shared constraint test for an account variable. The resolver reports
/// detailed errors; the UI uses this boolean check when it offers or creates an
/// account for a variable.
/// </summary>
public static class AccountConstraintRules
{
    public static bool Satisfies(
        Account account,
        AccountConstraint? constraint,
        IReadOnlyDictionary<Guid, Account> accounts)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(accounts);

        if (account.IsGroup || !account.IsActive)
            return false;

        if (constraint is null)
            return true;

        if (constraint.AccountType is { } type && account.Type != type)
            return false;

        if (constraint.ParentAccountId is { } parentId && !InSubtree(account, parentId, accounts))
            return false;

        if (constraint.LeafOnly && accounts.Values.Any(candidate => candidate.ParentId == account.Id))
            return false;

        return true;
    }

    private static bool InSubtree(
        Account account,
        Guid rootId,
        IReadOnlyDictionary<Guid, Account> accounts)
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
}
