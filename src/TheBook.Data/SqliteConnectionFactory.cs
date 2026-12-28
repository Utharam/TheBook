using Microsoft.Data.Sqlite;

namespace TheBook.Data;

internal static class SqliteConnectionFactory
{
    public static string BuildConnectionString(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true,
        }.ToString();

    public static async Task<SqliteConnection> OpenAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(BuildConnectionString(path));
        try
        {
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=DELETE; PRAGMA busy_timeout=5000;";
            await command.ExecuteNonQueryAsync(cancellationToken);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public static string BuildReadOnlyConnectionString(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            ForeignKeys = true,
        }.ToString();

    public static async Task<SqliteConnection> OpenReadOnlyAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(BuildReadOnlyConnectionString(path));
        try
        {
            await connection.OpenAsync(cancellationToken);

            // Read-only connections never set the journal mode (that can touch the
            // file) or take the app's .ledger.lock; query_only is a second guard
            // against accidental writes.
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA busy_timeout=5000; PRAGMA query_only=ON;";
            await command.ExecuteNonQueryAsync(cancellationToken);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
