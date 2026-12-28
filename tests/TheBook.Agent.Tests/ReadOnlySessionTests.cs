using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.Exceptions;
using TheBook.Reports;

namespace TheBook.Agent.Tests;

public sealed class ReadOnlySessionTests : ToolTestBase
{
    [Fact]
    public async Task Read_only_open_works_while_writer_holds_lock_and_disposal_leaves_lock_intact()
    {
        var path = TempBook();
        await using var writer = await BookSession.CreateAsync(path, Settings());
        await SeedAsync(writer);

        Assert.True(File.Exists(path + ".lock"));

        await using (var reader = await BookSession.OpenReadOnlyAsync(path))
        {
            Assert.Equal(Path.GetFullPath(path), reader.Path);
            Assert.Equal("Test Books", reader.Settings.Name);

            var report = await new TrialBalanceService().BuildAsync(
                reader,
                new DateOnly(2026, 4, 1),
                new DateOnly(2026, 4, 30));
            Assert.True(report.Totals.IsBalanced);
            Assert.Equal(63000, report.Totals.ClosingDebitMinor);

            await Assert.ThrowsAsync<SqliteException>(async () =>
            {
                await using var command = reader.Connection.CreateCommand();
                command.CommandText = "DELETE FROM accounts WHERE code = '1000';";
                await command.ExecuteNonQueryAsync();
            });
        }

        // The read-only session did not take or release the app's lock.
        Assert.True(File.Exists(path + ".lock"));
        await Assert.ThrowsAsync<BookLockedException>(() => BookSession.OpenAsync(path));
        Assert.NotEmpty(await new AccountRepository(writer).GetAllAsync());
    }

    [Fact]
    public async Task Read_only_open_takes_no_lock_and_coexists_with_a_writer()
    {
        var path = TempBook();
        var seeded = await CreateSeededBookAsync(path);

        // Creation leaves an unlocked .lock file behind; remove it so we can
        // observe that read-only access never creates one.
        File.Delete(path + ".lock");

        await using (var reader = await BookSession.OpenReadOnlyAsync(path))
        {
            Assert.False(File.Exists(path + ".lock"));

            await using var writer = await BookSession.OpenAsync(path);
            Assert.True(File.Exists(path + ".lock"));

            await PostAsync(
                writer,
                Draft(
                    VoucherType.Journal,
                    new DateOnly(2026, 4, 25),
                    "Late April sale",
                    "INV-9",
                    (seeded.CashId, -5000),
                    (seeded.SalesId, 5000)));

            var report = await new TrialBalanceService().BuildAsync(
                reader,
                new DateOnly(2026, 4, 1),
                new DateOnly(2026, 4, 30));
            Assert.Equal(68000, report.Totals.ClosingDebitMinor);
        }

        await using var reopened = await BookSession.OpenAsync(path);
        Assert.Equal("Test Books", reopened.Settings.Name);
    }

    [Fact]
    public async Task Read_only_open_refuses_newer_schema()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            await SetUserVersionAsync(session, 999);
        }

        await Assert.ThrowsAsync<BookVersionException>(() => BookSession.OpenReadOnlyAsync(path));
    }

    [Fact]
    public async Task Read_only_open_refuses_older_schema_with_clear_message()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            await SetUserVersionAsync(session, 0);
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookSession.OpenReadOnlyAsync(path));
        Assert.Contains("schema version 0", exception.Message, StringComparison.Ordinal);
        Assert.Contains($"requires schema version {MigrationRunner.CurrentVersion}", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_only_open_missing_file_creates_nothing()
    {
        var missing = TempBook("missing.ledger");

        await Assert.ThrowsAsync<FileNotFoundException>(() => BookSession.OpenReadOnlyAsync(missing));

        Assert.False(File.Exists(missing));
        Assert.False(File.Exists(missing + ".lock"));
    }

    [Fact]
    public async Task Tool_host_reads_while_writer_holds_lock_and_host_disposal_keeps_lock()
    {
        var path = TempBook();
        await using var writer = await BookSession.CreateAsync(path, Settings());
        await SeedAsync(writer);

        var host = new BookToolHost(path, todayProvider: () => FixedToday);
        var (result, json) = await CallAsync(host, ToolCatalog.BookSummary);
        Assert.False(result.IsError);
        Assert.Equal("Test Books", json.GetProperty("name").GetString());

        await host.DisposeAsync();

        Assert.True(File.Exists(path + ".lock"));
        await Assert.ThrowsAsync<BookLockedException>(() => BookSession.OpenAsync(path));
    }

    private static async Task SetUserVersionAsync(BookSession session, int version)
    {
        await using var command = session.Connection.CreateCommand();
        command.CommandText = $"PRAGMA user_version = {version};";
        await command.ExecuteNonQueryAsync();
    }
}
