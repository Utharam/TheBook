using System.Data;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Data.Audit;

namespace TheBook.Data;

/// <summary>
/// Persists per-book feature flags in <c>book_features</c>. Missing or malformed
/// rows fall back to <see cref="BookFeatures.Default"/>. Updates write only changed
/// keys and append a <c>feature_toggled</c> audit event in the same transaction.
/// Feature flags are hide-only: this repository never touches vouchers, lines, or
/// ledger tables.
/// </summary>
public sealed class BookFeaturesRepository(BookSession session)
{
    /// <summary>
    /// Returns the book's effective features: stored values merged over defaults.
    /// Pass the caller's transaction to read within an open write transaction.
    /// </summary>
    public async Task<BookFeatures> GetAsync(
        SqliteTransaction? tx = null,
        CancellationToken ct = default)
    {
        var rows = await session.Connection.QueryAsync<FeatureRow>(
            new CommandDefinition(
                "SELECT key, value_json FROM book_features;",
                transaction: tx,
                cancellationToken: ct));

        return BookFeatures.FromJsonValues(
            rows.Select(row => new KeyValuePair<string, string>(row.key, row.value_json)));
    }

    /// <summary>
    /// Saves the given features, writing only keys whose effective value changed,
    /// and logs a <c>feature_toggled</c> audit event when anything changed.
    /// </summary>
    public Task<BookFeatures> SetAsync(BookFeatures features, CancellationToken ct = default) =>
        SaveAsync(features, ct);

    /// <summary>Alias for <see cref="SetAsync"/> for callers that think in terms of updates.</summary>
    public Task<BookFeatures> UpdateAsync(BookFeatures features, CancellationToken ct = default) =>
        SaveAsync(features, ct);

    private async Task<BookFeatures> SaveAsync(BookFeatures features, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(features);

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            var current = await GetAsync(tx, ct);
            var oldValues = current.ToJsonValues();
            var newValues = features.ToJsonValues();
            var changes = new List<FeatureChange>();

            foreach (var key in BookFeatureKeys.All)
            {
                var oldValue = oldValues[key];
                var newValue = newValues[key];
                if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
                {
                    changes.Add(new FeatureChange(key, oldValue, newValue));
                }
            }

            if (changes.Count == 0)
            {
                await tx.CommitAsync(ct);
                return current;
            }

            var updatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            foreach (var change in changes)
            {
                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        INSERT INTO book_features (key, value_json, updated_at)
                        VALUES (@key, @valueJson, @updatedAt)
                        ON CONFLICT(key) DO UPDATE SET
                            value_json = excluded.value_json,
                            updated_at = excluded.updated_at;
                        """,
                        new
                        {
                            key = change.Key,
                            valueJson = change.NewValue,
                            updatedAt,
                        },
                        tx,
                        cancellationToken: ct));
            }

            var summary =
                $"Updated book features: {string.Join(", ", changes.Select(change => $"{change.Key}={change.NewValue}"))}";
            var details = JsonSerializer.Serialize(new
            {
                changes = changes.Select(change => new
                {
                    key = change.Key,
                    from = change.OldValue,
                    to = change.NewValue,
                }).ToList(),
            });
            await new AuditEventRepository(session).AppendAsync(
                AuditEventTypes.FeatureToggled,
                AuditEntityTypes.BookFeatures,
                null,
                summary,
                details,
                tx,
                ct);

            await tx.CommitAsync(ct);
            return features;
        }
        catch
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; there is nothing left to undo.
            }

            throw;
        }
    }

    private sealed record FeatureRow(string key, string value_json);

    private sealed record FeatureChange(string Key, string OldValue, string NewValue);
}
