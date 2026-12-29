using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;

namespace TheBook.Data;

public sealed class AccountRepository(BookSession session)
{
    public async Task<IReadOnlyList<Account>> GetAllAsync(
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var rows = await session.Connection.QueryAsync<AccountRow>(
            new CommandDefinition(
                """
                SELECT id, parent_id, code, name, type, is_group, is_active, description, is_bill_wise
                FROM accounts
                ORDER BY code;
                """,
                transaction: tx,
                cancellationToken: cancellationToken));

        return rows.Select(r => r.ToAccount()).ToList();
    }

    public async Task<Account?> GetAsync(
        Guid id,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var row = await session.Connection.QuerySingleOrDefaultAsync<AccountRow>(
            new CommandDefinition(
                """
                SELECT id, parent_id, code, name, type, is_group, is_active, description, is_bill_wise
                FROM accounts
                WHERE id = @id;
                """,
                new { id = id.ToString("N", CultureInfo.InvariantCulture) },
                tx,
                cancellationToken: cancellationToken));

        return row?.ToAccount();
    }

    public async Task<Account> InsertAsync(
        Account account,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        var now = Timestamp();

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO accounts (
                    id, parent_id, code, name, type, is_group, is_active, description,
                    is_bill_wise, sort_order, created_at, updated_at)
                VALUES (
                    @id, @parentId, @code, @name, @type, @isGroup, @isActive, @description,
                    @isBillWise, 0, @now, @now);
                """,
                new
                {
                    id = account.Id.ToString("N", CultureInfo.InvariantCulture),
                    parentId = NullIfEmpty(account.ParentId),
                    code = account.Code,
                    name = account.Name,
                    type = account.Type.ToString(),
                    isGroup = ToInt(account.IsGroup),
                    isActive = ToInt(account.IsActive),
                    description = account.Description,
                    isBillWise = ToInt(account.IsBillWise),
                    now,
                },
                tx,
                cancellationToken: cancellationToken));

        ThrowIfMissing(affected, "account", account.Id);
        return account;
    }

    public async Task UpdateAsync(
        Account account,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        var now = Timestamp();

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE accounts
                SET parent_id = @parentId,
                    code = @code,
                    name = @name,
                    type = @type,
                    is_group = @isGroup,
                    description = @description,
                    is_bill_wise = @isBillWise,
                    updated_at = @now
                WHERE id = @id;
                """,
                new
                {
                    id = account.Id.ToString("N", CultureInfo.InvariantCulture),
                    parentId = NullIfEmpty(account.ParentId),
                    code = account.Code,
                    name = account.Name,
                    type = account.Type.ToString(),
                    isGroup = ToInt(account.IsGroup),
                    description = account.Description,
                    isBillWise = ToInt(account.IsBillWise),
                    now,
                },
                tx,
                cancellationToken: cancellationToken));

        ThrowIfMissing(affected, "account", account.Id);
    }

    public async Task DeactivateAsync(
        Guid id,
        SqliteTransaction? tx = null,
        CancellationToken cancellationToken = default)
    {
        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE accounts
                SET is_active = 0, updated_at = @now
                WHERE id = @id;
                """,
                new
                {
                    id = id.ToString("N", CultureInfo.InvariantCulture),
                    now = Timestamp(),
                },
                tx,
                cancellationToken: cancellationToken));

        ThrowIfMissing(affected, "account", id);
    }

    private sealed record AccountRow(
        string id,
        string? parent_id,
        string code,
        string name,
        string type,
        long is_group,
        long is_active,
        string? description,
        long is_bill_wise)
    {
        public Account ToAccount() => new(
            Guid.ParseExact(id, "N"),
            parent_id is null ? null : Guid.ParseExact(parent_id, "N"),
            code,
            name,
            Enum.Parse<AccountType>(type),
            is_group == 1,
            is_active == 1,
            description,
            is_bill_wise == 1);
    }

    private static string? NullIfEmpty(Guid? id) =>
        id?.ToString("N", CultureInfo.InvariantCulture);

    private static long ToInt(bool value) => value ? 1 : 0;

    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    private static void ThrowIfMissing(int affected, string kind, Guid id)
    {
        if (affected == 0)
        {
            throw new KeyNotFoundException($"The {kind} {id} does not exist.");
        }
    }
}
