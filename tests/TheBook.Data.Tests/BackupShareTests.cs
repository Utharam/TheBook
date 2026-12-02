using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

public class BackupShareTests : BookTest
{
    [Fact]
    public async Task Share_copy_works_after_closing()
    {
        var source = TempBook();
        var destination = Path.Combine(TempDirectory(), "copy.ledger");
        var session = await BookSession.CreateAsync(source, Settings());
        await session.DisposeAsync();
        await ShareService.CopyAsync(source, destination);
        await using var reopened = await BookSession.OpenAsync(destination);
        Assert.True(File.Exists(destination));
        Assert.Equal("Test Books", reopened.Settings.Name);
    }

    [Fact]
    public async Task Backup_creates_readable_copy()
    {
        var source = TempBook();
        var backupPath = Path.Combine(TempDirectory(), "backup.ledger");

        await using (var session = await BookSession.CreateAsync(source, Settings()))
        {
            await BackupService.CreateBackupAsync(session, backupPath);
        }

        await using var reopened = await BookSession.OpenAsync(backupPath);
        Assert.Equal("Test Books", reopened.Settings.Name);
    }

    [Fact]
    public async Task Backup_overwrites_an_existing_destination()
    {
        var firstBook = TempBook();
        var secondBook = Path.Combine(TempDirectory(), "second.ledger");
        var backupPath = Path.Combine(TempDirectory(), "backup.ledger");

        await using (var first = await BookSession.CreateAsync(firstBook, Settings()))
        {
            await BackupService.CreateBackupAsync(first, backupPath);
        }

        var secondSettings = Settings() with { Name = "Second Books" };
        await using (var second = await BookSession.CreateAsync(secondBook, secondSettings))
        {
            await BackupService.CreateBackupAsync(second, backupPath);
        }

        await using var reopened = await BookSession.OpenAsync(backupPath);
        Assert.Equal("Second Books", reopened.Settings.Name);
    }

    [Fact]
    public async Task Share_rejects_a_missing_source()
    {
        var missing = Path.Combine(TempDirectory(), "missing.ledger");
        var destination = Path.Combine(TempDirectory(), "copy.ledger");

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => ShareService.CopyAsync(missing, destination));
    }

    [Fact]
    public async Task Share_rejects_copying_a_book_onto_itself()
    {
        var source = TempBook();
        await using var session = await BookSession.CreateAsync(source, Settings());

        await Assert.ThrowsAsync<ArgumentException>(
            () => ShareService.CopyAsync(source, source));
    }

    [Fact]
    public async Task Backup_rejects_a_backup_onto_the_open_book()
    {
        var source = TempBook();
        await using var session = await BookSession.CreateAsync(source, Settings());

        await Assert.ThrowsAsync<ArgumentException>(
            () => BackupService.CreateBackupAsync(session, source));
    }
}
