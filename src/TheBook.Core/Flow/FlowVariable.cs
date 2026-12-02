using TheBook.Core;

namespace TheBook.Core.Flow;

public enum FlowVariableType
{
    Account,
    Text,
    Date,
    Money
}

/// <summary>
/// Optional picker constraints for an <see cref="FlowVariableType.Account"/> variable.
/// </summary>
public sealed record AccountConstraint(
    AccountType? AccountType,
    Guid? ParentAccountId,
    bool LeafOnly,
    bool ActiveOnly);

/// <summary>
/// A typed, named input of a flow. Keys are unique within the template and must match
/// <c>[A-Za-z][A-Za-z0-9_-]*</c>; they double as narration token names.
/// </summary>
public sealed record FlowVariable(
    string Key,
    string Label,
    FlowVariableType Type,
    bool Required,
    string? DefaultValue,
    AccountConstraint? AccountConstraint);
