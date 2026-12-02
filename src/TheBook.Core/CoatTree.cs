namespace TheBook.Core;

/// <summary>
/// Structural operations over the chart of accounts: hierarchy construction, invariant checks,
/// and signed balance rollups. All operations are pure and tolerant of malformed input so that
/// validation can report problems rather than throw.
/// </summary>
public static class CoatTree
{
    public static IReadOnlyList<AccountNode> Build(IReadOnlyList<Account> accounts)
    {
        var byId = new Dictionary<Guid, Account>();
        foreach (var account in accounts)
            byId.TryAdd(account.Id, account);

        var childrenByParent = new Dictionary<Guid, List<Account>>();
        foreach (var account in accounts)
        {
            if (account.ParentId is not Guid parentId) continue;
            if (parentId == account.Id || !byId.ContainsKey(parentId)) continue;

            if (!childrenByParent.TryGetValue(parentId, out var children))
                childrenByParent[parentId] = children = new List<Account>();
            children.Add(account);
        }

        IReadOnlyList<AccountNode> ChildrenOf(Guid id, HashSet<Guid> path)
        {
            if (!path.Add(id))
                return Array.Empty<AccountNode>();

            if (!childrenByParent.TryGetValue(id, out var children))
            {
                path.Remove(id);
                return Array.Empty<AccountNode>();
            }

            var nodes = new List<AccountNode>(children.Count);
            foreach (var child in children)
                nodes.Add(new AccountNode(child, ChildrenOf(child.Id, path)));

            path.Remove(id);
            return nodes;
        }

        var roots = new List<AccountNode>();
        foreach (var account in accounts)
        {
            if (account.ParentId is Guid parentId && byId.ContainsKey(parentId) && parentId != account.Id)
                continue;

            roots.Add(new AccountNode(account, ChildrenOf(account.Id, new HashSet<Guid>())));
        }

        return roots;
    }

    public static IReadOnlyList<string> Validate(IReadOnlyList<Account> accounts)
    {
        var errors = new List<string>();
        var byId = new Dictionary<Guid, Account>();
        foreach (var account in accounts)
        {
            if (!byId.TryAdd(account.Id, account))
                errors.Add($"Duplicate account id '{account.Id}'.");
        }

        foreach (var duplicated in accounts
                     .GroupBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            errors.Add($"Duplicate account code '{duplicated.Key}'.");
        }

        foreach (var account in accounts)
        {
            if (account.ParentId is not Guid parentId) continue;

            if (!byId.TryGetValue(parentId, out var parent))
            {
                errors.Add($"Account '{account.Code}' references a parent account that does not exist.");
                continue;
            }

            if (!parent.IsGroup)
                errors.Add($"Account '{account.Code}' has a posting account as its parent.");
            if (parent.Type != account.Type)
                errors.Add($"Account '{account.Code}' has a different type from its parent.");
        }

        foreach (var account in accounts)
        {
            var seen = new HashSet<Guid> { account.Id };
            var current = account;
            while (current.ParentId is Guid parentId)
            {
                if (!seen.Add(parentId))
                {
                    errors.Add($"Account hierarchy contains a cycle at '{account.Code}'.");
                    break;
                }

                if (!byId.TryGetValue(parentId, out var parent))
                    break; // Missing parents are reported above.

                current = parent;
            }
        }

        return errors;
    }

    public static long RollupSignedBalance(
        Guid groupId,
        IReadOnlyDictionary<Guid, long> signedByAccount,
        IReadOnlyList<Account> accounts)
    {
        var byId = new Dictionary<Guid, Account>();
        var childrenByParent = new Dictionary<Guid, List<Guid>>();
        foreach (var account in accounts)
        {
            byId.TryAdd(account.Id, account);
            if (account.ParentId is not Guid parentId) continue;

            if (!childrenByParent.TryGetValue(parentId, out var children))
                childrenByParent[parentId] = children = new List<Guid>();
            children.Add(account.Id);
        }

        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(groupId);
        long total = 0;

        while (pending.Count > 0)
        {
            var id = pending.Pop();
            if (!visited.Add(id)) continue;

            if (byId.TryGetValue(id, out var account) && !account.IsGroup
                && signedByAccount.TryGetValue(id, out var signed))
            {
                total += signed;
            }

            if (childrenByParent.TryGetValue(id, out var children))
            {
                foreach (var child in children)
                    pending.Push(child);
            }
        }

        return total;
    }
}
