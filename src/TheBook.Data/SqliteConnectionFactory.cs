using Microsoft.Data.Sqlite;

namespace TheBook.Data;

internal static class SqliteConnectionFactory
{
    private const string CipherParameters = "cipher=sqlcipher&legacy=4";

    static SqliteConnectionFactory()
    {
        // SQLite3MC provides the native library and the SQLCipher-compatible
        // cipher scheme; initialise the SQLitePCLRaw provider once per process.
        SQLitePCL.Batteries_V2.Init();
    }

    public static string BuildConnectionString(string path, string? password = null)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = BuildDataSource(path, password),
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true,
        };
        if (!string.IsNullOrEmpty(password))
        {
            builder.Password = password;
        }

        return builder.ToString();
    }

    public static Task<SqliteConnection> OpenAsync(
        string path,
        CancellationToken cancellationToken = default) =>
        OpenAsync(path, password: null, cancellationToken);

    public static async Task<SqliteConnection> OpenAsync(
        string path,
        string? password,
        CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(BuildConnectionString(path, password));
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

    public static string BuildReadOnlyConnectionString(string path, string? password = null)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = BuildDataSource(path, password),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            ForeignKeys = true,
        };
        if (!string.IsNullOrEmpty(password))
        {
            builder.Password = password;
        }

        return builder.ToString();
    }

    public static Task<SqliteConnection> OpenReadOnlyAsync(
        string path,
        CancellationToken cancellationToken = default) =>
        OpenReadOnlyAsync(path, password: null, cancellationToken);

    public static async Task<SqliteConnection> OpenReadOnlyAsync(
        string path,
        string? password,
        CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(BuildReadOnlyConnectionString(path, password));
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

    /// <summary>
    /// Builds a SQLite URI that always selects SQLCipher 4 through SQLite3MC.
    /// An unencrypted book opens with the same URI and no password, so `PRAGMA
    /// rekey` can later encrypt it in place with the matching cipher scheme.
    /// </summary>
    private static string BuildDataSource(string path, string? password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
        var separator = uri.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{uri}{separator}{CipherParameters}";
    }
}
