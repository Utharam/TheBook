using System.Globalization;
using Microsoft.Data.Sqlite;
using TheBook.Data.Exceptions;

namespace TheBook.Data;

public sealed class MigrationRunner
{
    internal const int CurrentVersion = 1;

    private const string InitialMigrationResource = "TheBook.Data.Migrations.001_initial.sql";

    public static async Task ApplyAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var version = await ReadSchemaVersionAsync(connection, cancellationToken);
        if (version > CurrentVersion)
        {
            throw new BookVersionException(
                $"The book file uses schema version {version}, but this version of The Book supports " +
                $"up to version {CurrentVersion}. Update The Book to open it.");
        }

        if (version == CurrentVersion)
        {
            return;
        }

        var migrationSql = await ReadInitialMigrationAsync(cancellationToken);

        await using var transaction =
            (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var migration = connection.CreateCommand())
        {
            migration.Transaction = transaction;
            migration.CommandText = migrationSql;
            await migration.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var record = connection.CreateCommand())
        {
            record.Transaction = transaction;
            record.CommandText =
                "INSERT INTO schema_migrations (version, applied_at) VALUES ($version, $appliedAt);";
            record.Parameters.AddWithValue("$version", CurrentVersion);
            record.Parameters.AddWithValue(
                "$appliedAt",
                DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            await record.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var setVersion = connection.CreateCommand())
        {
            setVersion.Transaction = transaction;
            setVersion.CommandText = FormattableString.Invariant($"PRAGMA user_version = {CurrentVersion};");
            await setVersion.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    internal static async Task<int> ReadSchemaVersionAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static async Task<string> ReadInitialMigrationAsync(CancellationToken cancellationToken)
    {
        var assembly = typeof(MigrationRunner).Assembly;
        await using var stream = assembly.GetManifestResourceStream(InitialMigrationResource)
            ?? throw new InvalidOperationException(
                $"Embedded migration resource '{InitialMigrationResource}' was not found.");

        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
