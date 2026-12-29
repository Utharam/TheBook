using TheBook.Core;

namespace TheBook.Data.Tests;

public sealed class AccountRepositoryTests : BookTest
{
    [Fact]
    public async Task Update_persists_is_group()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new AccountRepository(session);
        var account = await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "9000", "Test Account", AccountType.Asset, false, true, null));

        await repository.UpdateAsync(account with { IsGroup = true });

        var reloaded = await repository.GetAsync(account.Id);
        Assert.NotNull(reloaded);
        Assert.True(reloaded.IsGroup);
    }

    [Fact]
    public async Task Is_bill_wise_defaults_false_and_update_toggles_it()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new AccountRepository(session);
        var account = await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1200", "Customers", AccountType.Asset, false, true, null));

        var initial = await repository.GetAsync(account.Id);
        Assert.NotNull(initial);
        Assert.False(initial!.IsBillWise);
        Assert.All(await repository.GetAllAsync(), item => Assert.False(item.IsBillWise));

        await repository.UpdateAsync(account with { IsBillWise = true });
        var enabled = await repository.GetAsync(account.Id);
        Assert.NotNull(enabled);
        Assert.True(enabled!.IsBillWise);
        Assert.True((await repository.GetAllAsync()).Single(a => a.Id == account.Id).IsBillWise);

        await repository.UpdateAsync(enabled with { IsBillWise = false });
        Assert.False((await repository.GetAsync(account.Id))!.IsBillWise);
    }

    [Fact]
    public async Task Insert_persists_is_bill_wise()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new AccountRepository(session);
        var account = await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "2100", "Suppliers", AccountType.Liability,
                false, true, null, IsBillWise: true));

        var reloaded = await repository.GetAsync(account.Id);
        Assert.NotNull(reloaded);
        Assert.True(reloaded!.IsBillWise);
    }
}
