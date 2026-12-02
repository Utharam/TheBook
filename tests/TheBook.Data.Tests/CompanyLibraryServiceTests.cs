using System.Text.Json.Nodes;
using TheBook.Core;

namespace TheBook.Data.Tests;

public class CompanyLibraryServiceTests : BookTest
{
    private string? _recentStorePath;

    private CompanyLibraryService NewService()
    {
        _recentStorePath = Path.Combine(TempDirectory(), "recent-books.json");
        return new CompanyLibraryService(new RecentBooksStore(_recentStorePath));
    }

    [Fact]
    public async Task Creates_opens_and_tracks_recent()
    {
        var service = NewService();
        var bookPath = TempBook();

        string createdPath;
        await using (var created = await service.CreateAsync(bookPath, Settings()))
        {
            Assert.Equal("Test Books", created.Settings.Name);
            createdPath = created.Path;
        }

        var recent = await service.GetRecentAsync();
        Assert.Single(recent);
        Assert.Equal("Test Books", recent[0].Name);
        Assert.Equal(createdPath, recent[0].Path);

        await using (var opened = await service.OpenAsync(bookPath))
        {
            Assert.Equal("Test Books", opened.Settings.Name);
        }

        recent = await service.GetRecentAsync();
        Assert.Single(recent);
    }

    [Fact]
    public async Task Removes_without_deleting_file()
    {
        var service = NewService();
        var bookPath = TempBook();

        await using (await service.CreateAsync(bookPath, Settings()))
        {
        }

        await service.RemoveRecentAsync(bookPath);

        Assert.Empty(await service.GetRecentAsync());
        Assert.True(File.Exists(bookPath));
    }

    [Fact]
    public async Task Recent_list_is_ordered_newest_first_and_persisted()
    {
        var service = NewService();
        var firstPath = TempBook();
        var secondPath = Path.Combine(Path.GetDirectoryName(firstPath)!, "second.ledger");

        await using (await service.CreateAsync(firstPath, Settings()))
        {
        }

        await Task.Delay(20);
        await using (await service.CreateAsync(secondPath, Settings()))
        {
        }

        var recent = await service.GetRecentAsync();
        Assert.Equal(2, recent.Count);
        Assert.Equal(secondPath, recent[0].Path);

        // A fresh service reading the same store file sees the same list.
        var reopenedService = new CompanyLibraryService(new RecentBooksStore(_recentStorePath!));
        var persisted = await reopenedService.GetRecentAsync();
        Assert.Equal(recent[0].Path, persisted[0].Path);
        Assert.Equal(recent[1].Path, persisted[1].Path);
    }

    [Fact]
    public async Task Tracking_replaces_existing_entry_for_same_book()
    {
        var service = NewService();
        var bookPath = TempBook();

        await using (await service.CreateAsync(bookPath, Settings()))
        {
        }

        await using (await service.OpenAsync(bookPath))
        {
        }

        var json = await File.ReadAllTextAsync(_recentStorePath!);
        var array = JsonNode.Parse(json)!.AsArray();
        Assert.Single(array);
    }
}
