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

        var temp = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var target = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = temp,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false,
                }.ToString()))
            {
                await target.OpenAsync(cancellationToken);
                // Microsoft.Data.Sqlite exposes the backup API synchronously; the copy
                // of a local book file is fast enough to not need an offload.
                session.Connection.BackupDatabase(target);
            }

            // Verify the copy: it must open, carry a supported schema version,
            // and contain a readable book record.
            await using (var verify = await BookSession.OpenAsync(temp, cancellationToken))
            {
            }

            // The verification session owned a .lock beside the copy; release it
            // before moving the verified file into place.
            TryDelete(temp + ".lock");
            File.Move(temp, destination, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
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
            // A held or disappearing file is not worth failing the backup for.
        }
    }
}
