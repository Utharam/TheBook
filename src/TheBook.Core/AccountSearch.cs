namespace TheBook.Core;

/// <summary>
/// Reusable case-insensitive account search over code and name. Shared by the
/// manual-journal account picker and the ledger account search so the matching
/// logic is not duplicated.
/// </summary>
public static class AccountSearch
{
    public static bool Matches(Account account, string? query)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var q = query.Trim();
        return account.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
            || account.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<Account> Filter(IEnumerable<Account> accounts, string? query, int limit = 50)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        if (limit < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        return accounts
            .Where(account => Matches(account, query))
            .OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }
}
