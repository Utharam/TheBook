using System.Globalization;
using Microsoft.Data.Sqlite;
using TheBook.Data.Exceptions;

namespace TheBook.Data;

public sealed class MigrationRunner
{
    public const int CurrentVersion = 6;

    private static readonly Migration[] Migrations =
    [
        new(1, "TheBook.Data.Migrations.001_initial.sql"),
        new(2, "TheBook.Data.Migrations.002_audit.sql"),
        new(3, "TheBook.Data.Migrations.003_book_features_fx.sql"),
        new(4, "TheBook.Data.Migrations.004_cost_centres.sql"),
        new(5, "TheBook.Data.Migrations.005_bill_by_bill.sql"),
        new(6, "TheBook.Data.Migrations.006_currencies.sql"),
    ];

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

        foreach (var migration in Migrations)
        {
            if (migration.Version <= version)
            {
                continue;
            }

            var migrationSql = await ReadMigrationAsync(migration.ResourceName, cancellationToken);
            await ApplyMigrationAsync(connection, migration.Version, migrationSql, cancellationToken);
        }

        var finalVersion = await ReadSchemaVersionAsync(connection, cancellationToken);
        if (finalVersion != CurrentVersion)
        {
            throw new InvalidOperationException(
                $"Schema migration finished at version {finalVersion}, expected {CurrentVersion}.");
        }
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

    private static async Task ApplyMigrationAsync(
        SqliteConnection connection,
        int version,
        string migrationSql,
        CancellationToken cancellationToken)
    {
        await using var transaction =
            (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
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
                record.Parameters.AddWithValue("$version", version);
                record.Parameters.AddWithValue(
                    "$appliedAt",
                    DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                await record.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var setVersion = connection.CreateCommand())
            {
                setVersion.Transaction = transaction;
                setVersion.CommandText = FormattableString.Invariant($"PRAGMA user_version = {version};");
                await setVersion.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var checkVersion = connection.CreateCommand())
            {
                checkVersion.Transaction = transaction;
                checkVersion.CommandText = "PRAGMA user_version;";
                var applied = Convert.ToInt32(
                    await checkVersion.ExecuteScalarAsync(cancellationToken),
                    CultureInfo.InvariantCulture);
                if (applied != version)
                {
                    throw new InvalidOperationException(
                        $"Schema migration {version} left the book at version {applied}.");
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; there is nothing left to undo.
            }

            throw;
        }
    }

    private static async Task<string> ReadMigrationAsync(
        string resourceName,
        CancellationToken cancellationToken)
    {
        var assembly = typeof(MigrationRunner).Assembly;
        await using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded migration resource '{resourceName}' was not found.");

        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private sealed record Migration(int Version, string ResourceName);
}
