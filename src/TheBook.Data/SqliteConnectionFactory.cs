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
}
