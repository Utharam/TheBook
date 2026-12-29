using System.Text;
using Dapper;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.Exceptions;

namespace TheBook.Data.Tests;

public sealed class BookSecurityTests : BookTest
{
    private const string AdminPassword = "admin-pass-123";
    private const string ViewerPassword = "viewer-pass-456";

    [Fact]
    public async Task Envelope_unlocks_only_with_the_right_profile_and_password()
    {
        var path = TempBook();
        var envelope = await BookSecurityStore.CreateAsync(
            path,
            BookSecurityStore.DefaultAdminUsername,
            AdminPassword,
            iterations: 1_000);

        var sidecar = await File.ReadAllTextAsync(BookSecurityStore.SidecarPath(path));
        Assert.DoesNotContain(AdminPassword, sidecar, StringComparison.Ordinal);
        Assert.Equal("admin", envelope.Profiles[0].Username);
        Assert.Equal(BookSecurityStore.AdminRole, envelope.Profiles[0].Role);
        Assert.DoesNotContain(Convert.ToBase64String(
            await BookSecurityStore.UnlockAsync(path, "admin", AdminPassword) ?? []), sidecar);

        var key = await BookSecurityStore.UnlockAsync(path, "admin", AdminPassword);
        Assert.NotNull(key);
        Assert.Equal(32, key!.Length);
        Assert.Null(await BookSecurityStore.UnlockAsync(path, "admin", "wrong-password"));
        Assert.Null(await BookSecurityStore.UnlockAsync(path, "nobody", AdminPassword));

        await BookSecurityStore.AddProfileAsync(
            path,
            "admin",
            AdminPassword,
            "viewer",
            ViewerPassword,
            iterations: 1_000);
        var viewerKey = await BookSecurityStore.UnlockAsync(path, "viewer", ViewerPassword);
        Assert.Equal(key, viewerKey);

        await Assert.ThrowsAsync<ArgumentException>(() => BookSecurityStore.AddProfileAsync(
            path, "admin", AdminPassword, "viewer", "another-pass-789", iterations: 1_000));
    }

    [Fact]
    public async Task Envelope_rejects_blank_profiles_and_short_passwords()
    {
        var path = TempBook();
        await Assert.ThrowsAsync<ArgumentException>(() => BookSecurityStore.CreateAsync(
            path, "  ", AdminPassword, iterations: 1_000));
        await Assert.ThrowsAsync<ArgumentException>(() => BookSecurityStore.CreateAsync(
            path, "admin", "short", iterations: 1_000));
        Assert.False(BookSecurityStore.IsProtected(path));
    }

    [Fact]
    public async Task Protected_book_hides_its_contents_and_requires_the_password()
    {
        var path = TempBook();
        var settings = Settings() with { Name = "Secret Company" };

        await using (var session = await BookSession.CreateAsync(path, settings))
        {
            Assert.False(session.IsEncrypted);
            Assert.Contains(
                "Secret Company",
                Encoding.UTF8.GetString(await ReadAllBytesSharedAsync(path)),
                StringComparison.Ordinal);

            await session.EnableEncryptionAsync("admin", AdminPassword);
            Assert.True(session.IsEncrypted);
            Assert.True(BookSecurityStore.IsProtected(path));
            var sidecar = await File.ReadAllTextAsync(BookSecurityStore.SidecarPath(path));
            Assert.DoesNotContain(AdminPassword, sidecar, StringComparison.Ordinal);
            Assert.Equal("admin", await BookSecurityStore.GetFirstUsernameAsync(path));

            // The current session stays usable after the in-place rekey.
            var name = await session.Connection.ExecuteScalarAsync<string>("SELECT name FROM book LIMIT 1;");
            Assert.Equal("Secret Company", name);
        }

        var bytes = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(path));
        Assert.DoesNotContain("Secret Company", bytes, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE TABLE", bytes, StringComparison.Ordinal);

        await Assert.ThrowsAsync<BookPasswordRequiredException>(() => BookSession.OpenAsync(path));
        await Assert.ThrowsAsync<InvalidBookPasswordException>(
            () => BookSession.OpenEncryptedAsync(path, "admin", "wrong-password"));
        await Assert.ThrowsAsync<BookPasswordRequiredException>(() => BookSession.OpenReadOnlyAsync(path));
        await Assert.ThrowsAsync<InvalidBookPasswordException>(
            () => BookSession.OpenReadOnlyAsync(path, "admin", "wrong-password"));

        await using (var reopened = await BookSession.OpenEncryptedAsync(path, "admin", AdminPassword))
        {
            Assert.True(reopened.IsEncrypted);
            Assert.Equal("admin", reopened.ProfileName);
            Assert.Equal("Secret Company", reopened.Settings.Name);
        }

        await using (var readOnly = await BookSession.OpenReadOnlyAsync(path, "admin", AdminPassword))
        {
            Assert.Equal("Secret Company", readOnly.Settings.Name);
            await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(
                () => readOnly.Connection.ExecuteAsync("DELETE FROM book;"));
        }
    }

    [Fact]
    public async Task Encrypted_backup_stays_encrypted_and_carries_the_sidecar()
    {
        var source = TempBook();
        var backup = Path.Combine(Path.GetDirectoryName(source)!, "backup.ledger");
        var settings = Settings() with { Name = "Secret Backup" };

        await using (var session = await BookSession.CreateAsync(source, settings))
        {
            await session.EnableEncryptionAsync("admin", AdminPassword);
            await BackupService.CreateBackupAsync(session, backup);
        }

        Assert.True(BookSecurityStore.IsProtected(backup));
        Assert.DoesNotContain(
            "Secret Backup",
            Encoding.UTF8.GetString(await File.ReadAllBytesAsync(backup)),
            StringComparison.Ordinal);
        await Assert.ThrowsAsync<BookPasswordRequiredException>(() => BookSession.OpenAsync(backup));

        await using var reopened = await BookSession.OpenEncryptedAsync(backup, "admin", AdminPassword);
        Assert.Equal("Secret Backup", reopened.Settings.Name);
    }

    [Fact]
    public async Task Share_copy_of_protected_book_copies_the_sidecar()
    {
        var source = TempBook();
        var copy = Path.Combine(Path.GetDirectoryName(source)!, "shared.ledger");
        var settings = Settings() with { Name = "Shared Secret" };

        await using (var session = await BookSession.CreateAsync(source, settings))
        {
            await session.EnableEncryptionAsync("admin", AdminPassword);
        }

        await ShareService.CopyAsync(source, copy);

        Assert.True(BookSecurityStore.IsProtected(copy));
        await Assert.ThrowsAsync<BookPasswordRequiredException>(() => BookSession.OpenAsync(copy));
        await using var reopened = await BookSession.OpenEncryptedAsync(copy, "admin", AdminPassword);
        Assert.Equal("Shared Secret", reopened.Settings.Name);
    }

    [Fact]
    public async Task Plain_backup_removes_a_stale_sidecar_at_the_destination()
    {
        var source = TempBook();
        var backup = Path.Combine(Path.GetDirectoryName(source)!, "plain-backup.ledger");
        await File.WriteAllTextAsync(BookSecurityStore.SidecarPath(backup), "stale");

        await using (var session = await BookSession.CreateAsync(source, Settings()))
        {
            await BackupService.CreateBackupAsync(session, backup);
        }

        Assert.False(File.Exists(BookSecurityStore.SidecarPath(backup)));
        await using var reopened = await BookSession.OpenAsync(backup);
        Assert.Equal("Test Books", reopened.Settings.Name);
    }

    private static async Task<byte[]> ReadAllBytesSharedAsync(string path)
    {
        await using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }
}
