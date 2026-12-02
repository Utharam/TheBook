using Microsoft.Data.Sqlite;

namespace TheBook.Data;

/// <summary>
/// Creates a backup of an open book through SQLite's backup API and verifies
/// that the copy actually opens before reporting success.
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

        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // A stale destination would be merged into by the backup API instead of
        // replaced cleanly; remove it first so the copy is exactly the book.
        if (File.Exists(destination))
        {
            File.Delete(destination);
        }

        await using (var target = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = destination,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ToString()))
        {
            await target.OpenAsync(cancellationToken);
            // Microsoft.Data.Sqlite exposes the backup API synchronously; the copy
            // of a local book file is fast enough to not need an offload.
            session.Connection.BackupDatabase(target);
        }

        try
        {
            // Verify the copy: it must open, carry a supported schema version,
            // and contain a readable book record.
            await using var verify = await BookSession.OpenAsync(destination, cancellationToken);
        }
        catch
        {
            // Never leave something that only looks like a backup behind.
            TryDelete(destination);
            throw;
        }

        // The verification session owned a .lock beside the copy; the file
        // stream is released on dispose, so the stale zero-byte file can go.
        TryDelete(destination + ".lock");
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
            // A held or disappearing file is not worth failing the backup for.
        }
    }
}
