using Microsoft.Data.Sqlite;

namespace TheBook.Data;

/// <summary>
/// Creates a backup of an open book through SQLite's backup API and verifies
/// that the copy actually opens before reporting success. Protected books keep
/// the same encryption key and get a copy of the security sidecar; plaintext
/// books remove any stale sidecar beside the destination.
/// </summary>
public static class BackupService
{
    public static async Task CreateBackupAsync(
        BookSession session,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var destination = Path.GetFullPath(destinationPath);
        var source = Path.GetFullPath(session.Path);
        if (string.Equals(destination, source, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The backup destination must differ from the open book file.",
                nameof(destinationPath));
        }

        var sourceSidecar = BookSecurityStore.SidecarPath(source);
        if (session.IsEncrypted && !File.Exists(sourceSidecar))
        {
            throw new InvalidOperationException(
                "The security profile beside this protected book is missing; the backup cannot be opened.");
        }

        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        var tempSidecar = BookSecurityStore.SidecarPath(temp);
        try
        {
            await using (var target = new SqliteConnection(
                SqliteConnectionFactory.BuildConnectionString(temp, session.CipherPassphrase)))
            {
                await target.OpenAsync(cancellationToken);
                // Microsoft.Data.Sqlite exposes the backup API synchronously; the copy
                // of a local book file is fast enough to not need an offload.
                session.Connection.BackupDatabase(target);
            }

            // Verify the copy: it must open, carry a supported schema version,
            // and contain a readable book record.
            if (session.IsEncrypted)
            {
                await using var verify = await BookSession.OpenWithKeyAsync(
                    temp, session.CipherPassphrase!, cancellationToken);
            }
            else
            {
                await using var verify = await BookSession.OpenAsync(temp, cancellationToken);
            }

            // The verification session owned a .lock beside the copy; release it
            // before moving the verified file into place.
            TryDelete(temp + ".lock");
            if (session.IsEncrypted)
            {
                File.Copy(sourceSidecar, tempSidecar, overwrite: true);
            }

            File.Move(temp, destination, overwrite: true);
            if (session.IsEncrypted)
            {
                File.Move(tempSidecar, BookSecurityStore.SidecarPath(destination), overwrite: true);
            }
            else
            {
                TryDelete(BookSecurityStore.SidecarPath(destination));
            }
        }
        catch
        {
            TryDelete(temp);
            TryDelete(tempSidecar);
            TryDelete(temp + ".lock");
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A held or disappearing file is not worth masking the copy failure.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
