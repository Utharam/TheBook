namespace TheBook.Core;

/// <summary>
/// A chart-of-accounts entry. A group is a structural parent; only non-group accounts are postable.
/// </summary>
public sealed record Account(
    Guid Id,
    Guid? ParentId,
    string Code,
    string Name,
    AccountType Type,
    bool IsGroup,
    bool IsActive,
    string? Description,
    bool IsBillWise = false);

/// <summary>
/// An account together with its nested children, as built by <see cref="CoatTree.Build"/>.
/// </summary>
public sealed record AccountNode(Account Account, IReadOnlyList<AccountNode> Children);
