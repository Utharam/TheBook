using Dapper;
using Microsoft.Data.Sqlite;

namespace TheBook.Data;

public sealed class SequenceRepository(BookSession session)
{
    /// <summary>
    /// Atomically allocates the next sequence value for a prefix and fiscal year, starting at 1.
    /// </summary>
    public async Task<int> NextAsync(
        SqliteTransaction tx,
        string prefix,
        int fiscalYear,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

        return await session.Connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                """
                INSERT INTO number_sequences (prefix, fiscal_year, next_value)
                VALUES (@prefix, @fiscalYear, 2)
                ON CONFLICT(prefix, fiscal_year) DO UPDATE SET next_value = next_value + 1
                RETURNING next_value - 1;
                """,
                new { prefix, fiscalYear },
                tx,
                cancellationToken: cancellationToken));
    }
}
