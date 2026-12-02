using TheBook.Core;

namespace TheBook.Core.Tests;

public class AccountTypeTests
{
    [Theory]
    [InlineData(AccountType.Asset, NormalSide.Debit)]
    [InlineData(AccountType.Expense, NormalSide.Debit)]
    [InlineData(AccountType.Liability, NormalSide.Credit)]
    [InlineData(AccountType.Equity, NormalSide.Credit)]
    [InlineData(AccountType.Revenue, NormalSide.Credit)]
    public void Normal_side_is_derived_from_type(AccountType type, NormalSide expected)
        => Assert.Equal(expected, type.GetNormalSide());
}
