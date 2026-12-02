using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

/// <summary>
/// The launcher's create-on-the-fly account flow uses the same constraints as
/// the resolver: account type, parent subtree, leaf-only, and active-only.
/// </summary>
public class AccountConstraintRulesTests
{
    [Fact]
    public void Matches_a_posting_account_of_the_required_type()
    {
        var accounts = FlowFixture.Accounts();

        Assert.True(AccountConstraintRules.Satisfies(
            accounts[FlowFixture.CashId],
            new AccountConstraint(AccountType.Asset, null, true, true),
            accounts));
        Assert.False(AccountConstraintRules.Satisfies(
            accounts[FlowFixture.SalesId],
            new AccountConstraint(AccountType.Asset, null, true, true),
            accounts));
    }

    [Fact]
    public void Rejects_groups_and_inactive_accounts()
    {
        var accounts = FlowFixture.Accounts();

        Assert.False(AccountConstraintRules.Satisfies(
            accounts[FlowFixture.GroupId], null, accounts));
        Assert.False(AccountConstraintRules.Satisfies(
            accounts[FlowFixture.InactiveId], null, accounts));
    }

    [Fact]
    public void Parent_constraint_requires_a_descendant()
    {
        var groupId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var otherGroupId = Guid.NewGuid();
        var child = new Account(Guid.NewGuid(), parentId, "1110", "Petty Cash", AccountType.Asset, false, true, null);
        var accounts = new Dictionary<Guid, Account>
        {
            [groupId] = new(groupId, null, "1", "Assets", AccountType.Asset, true, true, null),
            [parentId] = new(parentId, groupId, "1100", "Cash accounts", AccountType.Asset, true, true, null),
            [otherGroupId] = new(otherGroupId, null, "2", "Liabilities", AccountType.Liability, true, true, null),
            [child.Id] = child,
        };

        Assert.True(AccountConstraintRules.Satisfies(
            child, new AccountConstraint(null, parentId, true, true), accounts));
        Assert.True(AccountConstraintRules.Satisfies(
            child, new AccountConstraint(null, groupId, true, true), accounts));
        Assert.False(AccountConstraintRules.Satisfies(
            child, new AccountConstraint(null, otherGroupId, true, true), accounts));
    }
}
