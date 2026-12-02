using TheBook.Data;

namespace TheBook.Data.Tests;

public class AppSettingsStoreTests : BookTest
{
    private string SettingsPath() => Path.Combine(TempDirectory(), "settings.json");

    [Fact]
    public async Task Missing_file_returns_defaults()
    {
        var store = new AppSettingsStore(SettingsPath());

        var settings = await store.LoadAsync();

        Assert.Null(settings.Theme);
        Assert.Empty(settings.RecentBooks);
    }

    [Fact]
    public async Task Corrupt_file_returns_defaults()
    {
        var path = SettingsPath();
        await File.WriteAllTextAsync(path, "{ not json ");

        var store = new AppSettingsStore(path);

        var settings = await store.LoadAsync();
        Assert.Null(settings.Theme);
        Assert.Empty(settings.RecentBooks);
    }

    [Fact]
    public async Task Theme_round_trips()
    {
        var path = SettingsPath();
        var store = new AppSettingsStore(path);

        await store.SaveAsync(new AppSettings("Dark", []));

        var loaded = await new AppSettingsStore(path).LoadAsync();
        Assert.Equal("Dark", loaded.Theme);
        Assert.Empty(loaded.RecentBooks);
    }

    [Fact]
    public async Task Theme_and_recent_books_share_one_file()
    {
        var path = SettingsPath();
        var store = new AppSettingsStore(path);

        await store.SaveAsync(new AppSettings("Light", []));
        await store.MutateAsync(current =>
            current with
            {
                RecentBooks = [new RecentBook(@"C:\Books\acme.ledger", "Acme", DateTimeOffset.UtcNow)],
            });

        var loaded = await new AppSettingsStore(path).LoadAsync();
        Assert.Equal("Light", loaded.Theme);
        var recent = Assert.Single(loaded.RecentBooks);
        Assert.Equal("Acme", recent.Name);

        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"theme\"", json, StringComparison.Ordinal);
        Assert.Contains("\"recentBooks\"", json, StringComparison.Ordinal);
    }
}
