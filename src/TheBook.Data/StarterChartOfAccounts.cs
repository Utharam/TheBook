using System.Data;
using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;

namespace TheBook.Data;

/// <summary>
/// Seeds the editable starter chart of accounts for a new book: five structural
/// root groups plus the posting ledgers the sample flows and a first opening
/// balance need. Seeding is idempotent — a book that already has accounts is
/// left untouched.
/// </summary>
public static class StarterChartOfAccounts
{
    public static async Task SeedAsync(BookSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (await CountAsync(session, null, ct) > 0)
        {
            return;
        }

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            // Another writer may have seeded between the check above and the
            // transaction; re-check under the write lock before inserting.
            if (await CountAsync(session, tx, ct) > 0)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return;
            }

            var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var account in Definitions())
            {
                var id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
                ids[account.Code] = id;

                await session.Connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        INSERT INTO accounts (
                            id, parent_id, code, name, type, is_group, is_active,
                            description, sort_order, created_at, updated_at)
                        VALUES (
                            @id, @parentId, @code, @name, @type, @isGroup, 1,
                            @description, @sortOrder, @now, @now);
                        """,
                        new
                        {
                            id,
                            parentId = account.ParentCode is null
                                ? null
                                : ids[account.ParentCode],
                            code = account.Code,
                            name = account.Name,
                            type = account.Type.ToString(),
                            isGroup = account.IsGroup ? 1 : 0,
                            description = account.Description,
                            sortOrder = 0,
                            now,
                        },
                        tx,
                        cancellationToken: ct));
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; nothing to undo.
            }

            throw;
        }
    }

    private static Task<int> CountAsync(
        BookSession session,
        SqliteTransaction? tx,
        CancellationToken ct) =>
        session.Connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                "SELECT COUNT(*) FROM accounts;",
                transaction: tx,
                cancellationToken: ct));

    private static IReadOnlyList<SeedAccount> Definitions() =>
    [
        new("1", "Assets", AccountType.Asset, true, null),
        new("1000", "Cash", AccountType.Asset, false, "1"),
        new("1010", "Bank", AccountType.Asset, false, "1"),
        new("1100", "Accounts Receivable", AccountType.Asset, false, "1"),
        new("2", "Liabilities", AccountType.Liability, true, null),
        new("2000", "Accounts Payable", AccountType.Liability, false, "2"),
        new("3", "Equity", AccountType.Equity, true, null),
        new("3000", "Capital", AccountType.Equity, false, "3"),
        new("4", "Revenue", AccountType.Revenue, true, null),
        new("4000", "Sales", AccountType.Revenue, false, "4"),
        new("5", "Expenses", AccountType.Expense, true, null),
        new("5000", "Expenses", AccountType.Expense, false, "5"),
    ];

    private sealed record SeedAccount(
        string Code,
        string Name,
        AccountType Type,
        bool IsGroup,
        string? ParentCode,
        string? Description = null);
}
