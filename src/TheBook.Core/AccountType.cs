namespace TheBook.Core;

public enum AccountType
{
    Asset,
    Liability,
    Equity,
    Revenue,
    Expense
}

public enum NormalSide
{
    Debit,
    Credit
}

public static class AccountTypeExtensions
{
    public static NormalSide GetNormalSide(this AccountType type)
        => type is AccountType.Asset or AccountType.Expense
            ? NormalSide.Debit
            : NormalSide.Credit;
}
