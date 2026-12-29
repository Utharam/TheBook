using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

public sealed class CurrencyRepositoryTests : BookTest
{
    [Fact]
    public async Task Default_currencies_seed_and_can_be_customized_toggled_with_base_protected()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new CurrencyRepository(session);

        var all = await repository.GetCurrenciesAsync(includeDisabled: true);
        Assert.Equal(12, all.Count);
        Assert.Equal(3, all.Single(currency => currency.Code == "KWD").DecimalPlaces);
        Assert.Contains(all, currency => currency.Code == "INR" && currency.IsEnabled);
        Assert.Contains(all, currency => currency.Code == "AED" && currency.IsEnabled);
        Assert.True(all.Single(currency => currency.Code == "USD").IsEnabled);

        var disableBase = await repository.SetEnabledAsync("USD", false);
        Assert.False(disableBase.Success);
        Assert.Contains("base currency", string.Join(" ", disableBase.Errors), StringComparison.OrdinalIgnoreCase);

        var disableEur = await repository.SetEnabledAsync("EUR", false);
        Assert.True(disableEur.Success, string.Join(" ", disableEur.Errors));
        Assert.DoesNotContain(
            await repository.GetEnabledCurrenciesAsync(),
            currency => currency.Code == "EUR");

        var custom = await repository.SaveCurrencyAsync(new CurrencyInfo("XAU", "Gold Ounce", 4, true));
        Assert.True(custom.Success, string.Join(" ", custom.Errors));
        Assert.Equal(4, (await repository.GetCurrencyAsync("xau"))!.DecimalPlaces);
        Assert.True((await repository.GetCurrencyAsync("XAU"))!.IsEnabled);

        var invalid = await repository.SaveCurrencyAsync(new CurrencyInfo("US", "Too short", 2, true));
        Assert.False(invalid.Success);
        Assert.Contains("three letters", string.Join(" ", invalid.Errors), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task New_book_creation_keeps_only_selected_defaults_plus_base_enabled()
    {
        var settings = Settings() with
        {
            Currency = "INR",
            EnabledCurrencies = ["USD", "AED"],
        };
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var repository = new CurrencyRepository(session);

        var all = await repository.GetCurrenciesAsync(includeDisabled: true);
        Assert.Equal(12, all.Count);
        var enabled = all.Where(currency => currency.IsEnabled).Select(currency => currency.Code).Order().ToList();
        Assert.Equal(["AED", "INR", "USD"], enabled);
        Assert.False(all.Single(currency => currency.Code == "EUR").IsEnabled);
        Assert.True(all.Single(currency => currency.Code == "INR").IsEnabled);
        Assert.Equal(2, all.Single(currency => currency.Code == "INR").DecimalPlaces);
    }

    [Fact]
    public async Task Existing_book_upgrade_seeds_defaults_base_and_previously_used_currency()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            // Simulate a pre-v6 book with a custom base and a used currency code.
            await using (var command = session.Connection.CreateCommand())
            {
                command.CommandText =
                    """
                    UPDATE book SET base_currency = 'SGD';
                    DROP TABLE currencies;
                    DELETE FROM schema_migrations WHERE version = 6;
                    PRAGMA user_version = 5;
                    """;
                await command.ExecuteNonQueryAsync();
            }
        }

        await using var upgraded = await BookSession.OpenAsync(path);
        var repository = new CurrencyRepository(upgraded);
        var all = await repository.GetCurrenciesAsync(includeDisabled: true);
        Assert.Contains(all, currency => currency.Code == "USD" && currency.IsEnabled);
        Assert.Contains(all, currency => currency.Code == "SGD" && currency.IsEnabled);
        Assert.Equal(13, all.Count);
    }
}
