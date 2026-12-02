using TheBook.Core;

namespace TheBook.Core.Tests;

public sealed class OpeningBalanceBuilderTests
{
    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static readonly Guid CashId = Id(1);
    private static readonly Guid LoanId = Id(2);
    private static readonly Guid GroupId = Id(3);
    private static readonly Guid InactiveId = Id(4);
    private static readonly Guid UnknownId = Id(99);

    private static IReadOnlyDictionary<Guid, Account> Accounts() => new[]
    {
        new Account(CashId, null, "1000", "Cash", AccountType.Asset, false, true, null),
        new Account(LoanId, null, "2000", "Loan", AccountType.Liability, false, true, null),
        new Account(GroupId, null, "1100", "Current Assets", AccountType.Asset, true, true, null),
        new Account(InactiveId, null, "1050", "Closed Bank", AccountType.Asset, false, false, null),
    }.ToDictionary(a => a.Id);

    private static BookSettings Settings() => new("Test Book", "USD", 2, 1, new DateOnly(2026, 4, 1));

    private static OpeningBalanceInput Input(Guid accountId, DebitCredit side, long amountMinor) =>
        new(accountId, side, amountMinor);

    [Fact]
    public void Difference_is_reported()
    {
        var result = OpeningBalanceBuilder.Build(
            [Input(CashId, DebitCredit.Debit, 500), Input(LoanId, DebitCredit.Credit, 300)],
            Accounts(),
            Settings());

        Assert.False(result.IsBalanced);
        Assert.Equal(-200, result.DifferenceMinor);
        Assert.Single(result.Errors);
        Assert.Null(result.Draft);
    }

    [Fact]
    public void Balanced_inputs_build_an_opening_draft()
    {
        var result = OpeningBalanceBuilder.Build(
            [Input(CashId, DebitCredit.Debit, 500), Input(LoanId, DebitCredit.Credit, 500)],
            Accounts(),
            Settings());

        Assert.True(result.IsBalanced, string.Join(" ", result.Errors));
        Assert.Equal(0, result.DifferenceMinor);
        Assert.Empty(result.Errors);
        var draft = result.Draft!;
        Assert.Equal(VoucherType.Opening, draft.Type);
        Assert.Equal(new DateOnly(2026, 3, 31), draft.Date);
        Assert.Equal(
            [new VoucherLineDraft(CashId, -500, null), new VoucherLineDraft(LoanId, 500, null)],
            draft.Lines);
    }

    [Fact]
    public void Unknown_account_is_reported()
    {
        var result = OpeningBalanceBuilder.Build(
            [Input(UnknownId, DebitCredit.Debit, 500), Input(LoanId, DebitCredit.Credit, 500)],
            Accounts(),
            Settings());

        Assert.False(result.IsBalanced);
        Assert.Contains("unknown", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.Draft);
    }

    [Fact]
    public void Empty_inputs_are_not_balanced_and_have_no_draft()
    {
        var result = OpeningBalanceBuilder.Build([], Accounts(), Settings());

        Assert.False(result.IsBalanced);
        Assert.Null(result.Draft);
        Assert.Contains("two", string.Join(" ", result.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Group_and_inactive_accounts_are_reported()
    {
        var group = OpeningBalanceBuilder.Build(
            [Input(GroupId, DebitCredit.Debit, 500), Input(LoanId, DebitCredit.Credit, 500)],
            Accounts(), Settings());
        var inactive = OpeningBalanceBuilder.Build(
            [Input(InactiveId, DebitCredit.Debit, 500), Input(LoanId, DebitCredit.Credit, 500)],
            Accounts(), Settings());

        Assert.False(group.IsBalanced);
        Assert.Contains("group", string.Join(" ", group.Errors), StringComparison.OrdinalIgnoreCase);
        Assert.False(inactive.IsBalanced);
        Assert.Contains("inactive", string.Join(" ", inactive.Errors), StringComparison.OrdinalIgnoreCase);
        Assert.Null(group.Draft);
        Assert.Null(inactive.Draft);
    }
}
