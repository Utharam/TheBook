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
        Assert.Null(settings.Layout);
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
        Assert.Null(settings.Layout);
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

    [Fact]
    public async Task Layout_round_trips()
    {
        var path = SettingsPath();
        var store = new AppSettingsStore(path);

        await store.SaveAsync(new AppSettings("Dark", [], "Familiar"));

        var loaded = await new AppSettingsStore(path).LoadAsync();
        Assert.Equal("Familiar", loaded.Layout);
        Assert.Equal("Dark", loaded.Theme);
    }

    [Fact]
    public async Task Legacy_json_without_layout_loads_with_null_layout()
    {
        var path = SettingsPath();
        await File.WriteAllTextAsync(
            path,
            """
            {
              "theme": "Dark",
              "recentBooks": [
                { "path": "C:\\Books\\acme.ledger", "name": "Acme", "lastOpened": "2026-01-01T00:00:00Z" }
              ]
            }
            """);

        var loaded = await new AppSettingsStore(path).LoadAsync();

        Assert.Equal("Dark", loaded.Theme);
        Assert.Null(loaded.Layout);
        Assert.Equal("Acme", Assert.Single(loaded.RecentBooks).Name);
    }

    [Fact]
    public async Task Unknown_layout_value_is_preserved_for_caller_fallback()
    {
        // The store is storage only: an unrecognised name round-trips verbatim
        // and LayoutService.FromName maps it to the Utharam default.
        var path = SettingsPath();
        var store = new AppSettingsStore(path);

        await store.SaveAsync(new AppSettings(null, [], "SomethingElse"));

        var loaded = await new AppSettingsStore(path).LoadAsync();
        Assert.Equal("SomethingElse", loaded.Layout);
    }

    [Fact]
    public async Task MutateAsync_layout_preserves_theme_and_recent_books()
    {
        var path = SettingsPath();
        var store = new AppSettingsStore(path);
        await store.SaveAsync(new AppSettings(
            "Light",
            [new RecentBook(@"C:\Books\acme.ledger", "Acme", DateTimeOffset.UtcNow)]));

        await store.MutateAsync(current => current with { Layout = "Familiar" });

        var loaded = await new AppSettingsStore(path).LoadAsync();
        Assert.Equal("Familiar", loaded.Layout);
        Assert.Equal("Light", loaded.Theme);
        Assert.Equal("Acme", Assert.Single(loaded.RecentBooks).Name);
    }
}
