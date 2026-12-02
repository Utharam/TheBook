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
}
