using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Data.Tests;

public sealed class SampleFlowsTests : BookTest
{
    [Fact]
    public async Task Sample_flows_validate()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedStarterAccounts(session);

        await SampleFlows.SeedAsync(session);

        var templates = await new FlowTemplateRepository(session).ListAsync();
        var names = templates.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(7, templates.Count);
        foreach (var expected in new[]
                 {
                     "Cash Sale", "Credit Sale", "Receipt", "Payment",
                     "Contra", "Expense", "General Journal",
                 })
        {
            Assert.Contains(expected, names);
        }

        var accounts = (await new AccountRepository(session).GetAllAsync()).ToDictionary(a => a.Id);
        foreach (var template in templates)
        {
            Assert.True(template.IsActive);
            var validation = FlowTemplateValidator.Validate(template, accounts, Settings());
            Assert.Empty(validation.Errors);
            Assert.Empty(validation.Warnings);
        }
    }

    [Fact]
    public async Task Seed_is_idempotent()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedStarterAccounts(session);

        await SampleFlows.SeedAsync(session);
        await SampleFlows.SeedAsync(session);

        var templates = await new FlowTemplateRepository(session).ListAsync();
        Assert.Equal(7, templates.Count);
        Assert.Equal(7, templates.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Skips_flows_whose_required_accounts_are_missing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedStarterAccounts(session, includeSales: false);
        var warnings = new List<string>();

        await SampleFlows.SeedAsync(session, warnings.Add);

        var names = (await new FlowTemplateRepository(session).ListAsync())
            .Select(t => t.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(5, names.Count);
        Assert.DoesNotContain("Cash Sale", names);
        Assert.DoesNotContain("Credit Sale", names);
        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("Cash Sale", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("Credit Sale", StringComparison.Ordinal));
    }

    private static async Task SeedStarterAccounts(BookSession session, bool includeSales = true)
    {
        var repository = new AccountRepository(session);
        await repository.InsertAsync(new Account(
            Guid.NewGuid(), null, SampleFlows.AccountCodes.Cash, "Cash", AccountType.Asset, false, true, null));
        await repository.InsertAsync(new Account(
            Guid.NewGuid(), null, SampleFlows.AccountCodes.Bank, "Bank", AccountType.Asset, false, true, null));
        if (includeSales)
        {
            await repository.InsertAsync(new Account(
                Guid.NewGuid(), null, SampleFlows.AccountCodes.Sales, "Sales", AccountType.Revenue, false, true, null));
        }
    }
}
