using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

public class BookRepositoryTests : BookTest
{
    [Fact]
    public async Task Name_and_legal_name_update_and_refresh()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());
        var repository = new BookRepository(session);

        await repository.UpdateNameAsync("Renamed Books", "Renamed Books LLC");
        await session.RefreshSettingsAsync();

        Assert.Equal("Renamed Books", session.Settings.Name);
        Assert.Equal("Renamed Books LLC", await repository.GetLegalNameAsync());
    }

    [Fact]
    public async Task Core_settings_lock_after_first_voucher()
    {
        var path = TempBook();
        await using var session = await BookSession.CreateAsync(path, Settings());
        var repository = new BookRepository(session);

        Assert.False(await repository.HasAnyVoucherAsync());

        // Still empty: the core properties may change.
        var adjusted = new BookSettings(
            Settings().Name, "EUR", 0, 4, new DateOnly(2026, 7, 1));
        await repository.UpdateCoreAsync(adjusted);
        await session.RefreshSettingsAsync();
        Assert.Equal("EUR", session.Settings.Currency);

        var accountRepository = new AccountRepository(session);
        var cashId = (await accountRepository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        var capitalId = (await accountRepository.InsertAsync(
            new Account(Guid.NewGuid(), null, "3000", "Capital", AccountType.Equity, false, true, null))).Id;

        var post = await new PostingService(session).PostOpeningAsync(new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2026, 6, 30),
            "Opening balances",
            null,
            [
                new VoucherLineDraft(cashId, -10000, null),
                new VoucherLineDraft(capitalId, 10000, null),
            ]));
        Assert.True(post.Success);

        Assert.True(await repository.HasAnyVoucherAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.UpdateCoreAsync(adjusted));

        // The identity remains editable after the lock.
        await repository.UpdateNameAsync("Still Editable", null);
    }
}
