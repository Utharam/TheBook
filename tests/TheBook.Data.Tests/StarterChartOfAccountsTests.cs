using Dapper;
using TheBook.Core;

namespace TheBook.Data.Tests;

public sealed class StarterChartOfAccountsTests : BookTest
{
    [Fact]
    public async Task Starter_coa_creates_five_roots_and_posting_ledgers()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        await StarterChartOfAccounts.SeedAsync(session);

        var roots = session.Connection
            .Query<string>("SELECT name FROM accounts WHERE parent_id IS NULL ORDER BY code")
            .ToList();
        Assert.Equal(new[] { "Assets", "Liabilities", "Equity", "Revenue", "Expenses" }, roots);
        Assert.True(
            session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM accounts WHERE is_group = 0") >= 5);
    }

    [Fact]
    public async Task Starter_coa_contains_required_flow_codes_as_active_posting_accounts()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        await StarterChartOfAccounts.SeedAsync(session);

        var accounts = await new AccountRepository(session).GetAllAsync();
        foreach (var code in new[] { "1000", "1010", "4000", "1100", "2000", "3000", "5000" })
        {
            var account = Assert.Single(accounts, a => a.Code == code);
            Assert.False(account.IsGroup);
            Assert.True(account.IsActive);
        }

        Assert.Equal("Cash", accounts.Single(a => a.Code == "1000").Name);
        Assert.Equal("Bank", accounts.Single(a => a.Code == "1010").Name);
        Assert.Equal("Sales", accounts.Single(a => a.Code == "4000").Name);
    }

    [Fact]
    public async Task Starter_coa_is_structurally_valid_and_seeds_only_once()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        await StarterChartOfAccounts.SeedAsync(session);
        var first = await new AccountRepository(session).GetAllAsync();
        Assert.NotEmpty(first);
        Assert.Empty(CoatTree.Validate(first));

        await StarterChartOfAccounts.SeedAsync(session);
        var second = await new AccountRepository(session).GetAllAsync();
        Assert.Equal(first.Count, second.Count);
        Assert.Empty(CoatTree.Validate(second));
    }

    [Fact]
    public async Task Creating_a_book_seeds_the_starter_coa()
    {
        var service = new CompanyLibraryService(
            new RecentBooksStore(Path.Combine(TempDirectory(), "recent-books.json")));

        await using var session = await service.CreateAsync(TempBook(), Settings());

        var roots = session.Connection
            .Query<string>("SELECT name FROM accounts WHERE parent_id IS NULL ORDER BY code")
            .ToList();
        Assert.Equal(new[] { "Assets", "Liabilities", "Equity", "Revenue", "Expenses" }, roots);
    }
}
