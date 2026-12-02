using TheBook.Core;

namespace TheBook.Core.Tests;

public class AccountSearchTests
{
    private static Account Make(string code, string name, bool isActive = true, bool isGroup = false) =>
        new(Guid.NewGuid(), null, code, name, AccountType.Asset, isGroup, isActive, null);

    [Fact]
    public void Empty_query_returns_all_up_to_limit_ordered_by_code()
    {
        var accounts = new[] { Make("200", "B"), Make("100", "A"), Make("300", "C") };
        var result = AccountSearch.Filter(accounts, "");
        Assert.Equal(3, result.Count);
        Assert.Equal("100", result[0].Code);
        Assert.Equal("200", result[1].Code);
        Assert.Equal("300", result[2].Code);
    }

    [Fact]
    public void Whitespace_query_returns_all_up_to_limit_ordered_by_code()
    {
        var accounts = new[] { Make("200", "B"), Make("100", "A") };
        var result = AccountSearch.Filter(accounts, "   ");
        Assert.Equal(2, result.Count);
        Assert.Equal("100", result[0].Code);
    }

    [Fact]
    public void Matches_code_case_insensitive()
    {
        var account = Make("Cash", "Cash on hand");
        Assert.True(AccountSearch.Matches(account, "cash"));
        Assert.True(AccountSearch.Matches(account, "CASH"));
    }

    [Fact]
    public void Matches_name_case_insensitive()
    {
        var account = Make("1000", "Bank Account");
        Assert.True(AccountSearch.Matches(account, "bank"));
        Assert.True(AccountSearch.Matches(account, "BANK"));
    }

    [Fact]
    public void Filter_code_match()
    {
        var accounts = new[] { Make("1000", "Cash"), Make("2000", "Bank") };
        var result = AccountSearch.Filter(accounts, "1000");
        Assert.Single(result);
        Assert.Equal("1000", result[0].Code);
    }

    [Fact]
    public void Filter_name_match()
    {
        var accounts = new[] { Make("1000", "Cash"), Make("2000", "Bank") };
        var result = AccountSearch.Filter(accounts, "bank");
        Assert.Single(result);
        Assert.Equal("2000", result[0].Code);
    }

    [Fact]
    public void Filter_no_match()
    {
        var accounts = new[] { Make("1000", "Cash"), Make("2000", "Bank") };
        var result = AccountSearch.Filter(accounts, "zzz");
        Assert.Empty(result);
    }

    [Fact]
    public void Filter_ordering_by_code()
    {
        var accounts = new[] { Make("300", "C"), Make("100", "A"), Make("200", "B") };
        var result = AccountSearch.Filter(accounts, null);
        Assert.Equal(new[] { "100", "200", "300" }, result.Select(a => a.Code).ToArray());
    }

    [Fact]
    public void Filter_limit()
    {
        var accounts = Enumerable.Range(1, 10).Select(i => Make(i.ToString("D4"), $"Name {i}")).ToArray();
        var result = AccountSearch.Filter(accounts, "", 3);
        Assert.Equal(3, result.Count);
        Assert.Equal(new[] { "0001", "0002", "0003" }, result.Select(a => a.Code).ToArray());
    }

    [Fact]
    public void Null_query_matches_all()
    {
        var account = Make("1000", "Cash");
        Assert.True(AccountSearch.Matches(account, null));
    }

    [Fact]
    public void Whitespace_matches_all()
    {
        var account = Make("1000", "Cash");
        Assert.True(AccountSearch.Matches(account, "   "));
    }
}
