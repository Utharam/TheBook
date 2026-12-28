using System.Data;
using System.Globalization;
using Microsoft.Data.Sqlite;
using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Fast SQLite writer for a brand-new imported book. Applies temporary bulk
/// PRAGMAs, drops secondary/unique secondary indexes, inserts prepared
/// statements in short transactions, then restores indexes/sequences and the
/// normal rollback-journal mode. Callers delete the new book file on failure
/// or cancellation, so committed batches never leak into an existing book.
/// </summary>
internal sealed class TallyBulkBookWriter
{
    private static readonly string[] DropIndexStatements =
    [
        "DROP INDEX IF EXISTS ux_vouchers_number;",
        "DROP INDEX IF EXISTS ux_vouchers_reversal;",
        "DROP INDEX IF EXISTS ux_vouchers_opening;",
        "DROP INDEX IF EXISTS ix_vouchers_date;",
        "DROP INDEX IF EXISTS ix_vouchers_flow_run;",
        "DROP INDEX IF EXISTS ix_voucher_lines_voucher;",
        "DROP INDEX IF EXISTS ix_voucher_lines_account;",
    ];

    private static readonly string[] CreateIndexStatements =
    [
        "CREATE UNIQUE INDEX ux_vouchers_number ON vouchers(number);",
        "CREATE UNIQUE INDEX ux_vouchers_reversal ON vouchers(reversal_of_id) WHERE reversal_of_id IS NOT NULL;",
        "CREATE UNIQUE INDEX ux_vouchers_opening ON vouchers(type) WHERE type = 'Opening' AND is_reversed = 0 AND is_reversal = 0;",
        "CREATE INDEX ix_vouchers_date ON vouchers(date);",
        "CREATE INDEX ix_vouchers_flow_run ON vouchers(flow_run_id);",
        "CREATE INDEX ix_voucher_lines_voucher ON voucher_lines(voucher_id);",
        "CREATE INDEX ix_voucher_lines_account ON voucher_lines(account_id);",
    ];

    private readonly BookSession _session;
    private readonly Dictionary<(string Prefix, int FiscalYear), int> _nextSequences = [];
    private bool _prepared;

    public TallyBulkBookWriter(BookSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        var connection = _session.Connection;
        await ExecuteBatchAsync(
            connection,
            """
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            PRAGMA cache_size=-20000;
            PRAGMA temp_store=MEMORY;
            PRAGMA foreign_keys=ON;
            PRAGMA busy_timeout=5000;
            """,
            cancellationToken);
        await ExecuteBatchAsync(connection, string.Join("\n", DropIndexStatements), cancellationToken);
        await LoadSequencesAsync(connection, cancellationToken);
        _prepared = true;
    }

    public async Task<IReadOnlyDictionary<string, Account>> InsertAccountsAsync(
        IReadOnlyList<TallyPlannedAccount> plannedAccounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plannedAccounts);
        EnsurePrepared();

        var connection = _session.Connection;
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var byCode = new Dictionary<string, Account>(plannedAccounts.Count, StringComparer.Ordinal);

        await using var transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO accounts (
                    id, parent_id, code, name, type, is_group, is_active, description,
                    sort_order, created_at, updated_at)
                VALUES (
                    @id, @parentId, @code, @name, @type, @isGroup, 1, NULL,
                    0, @now, @now);
                """;
            var id = command.Parameters.Add("@id", SqliteType.Text);
            var parentId = command.Parameters.Add("@parentId", SqliteType.Text);
            var code = command.Parameters.Add("@code", SqliteType.Text);
            var name = command.Parameters.Add("@name", SqliteType.Text);
            var type = command.Parameters.Add("@type", SqliteType.Text);
            var isGroup = command.Parameters.Add("@isGroup", SqliteType.Integer);
            var timestamp = command.Parameters.Add("@now", SqliteType.Text);
            timestamp.Value = now;
            command.Prepare();

            foreach (var planned in plannedAccounts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Guid? resolvedParentId = null;
                if (!string.IsNullOrEmpty(planned.ParentCode))
                {
                    if (!byCode.TryGetValue(planned.ParentCode, out var parent))
                    {
                        throw new InvalidOperationException(
                            $"Account '{planned.Code}' references unknown parent code '{planned.ParentCode}'.");
                    }

                    resolvedParentId = parent.Id;
                }

                var account = new Account(
                    Guid.NewGuid(),
                    resolvedParentId,
                    planned.Code,
                    planned.Name,
                    planned.Type,
                    planned.IsGroup,
                    true,
                    null);
                byCode.Add(account.Code, account);

                id.Value = account.Id.ToString("N", CultureInfo.InvariantCulture);
                parentId.Value = resolvedParentId is { } parentValue
                    ? parentValue.ToString("N", CultureInfo.InvariantCulture)
                    : DBNull.Value;
                code.Value = account.Code;
                name.Value = account.Name;
                type.Value = account.Type.ToString();
                isGroup.Value = account.IsGroup ? 1 : 0;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return byCode;
        }
        catch
        {
            await RollbackQuietlyAsync(transaction).ConfigureAwait(false);
            throw;
        }
    }

    public async Task WriteBatchAsync(
        IReadOnlyList<VoucherDraft> drafts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        EnsurePrepared();
        if (drafts.Count == 0)
        {
            return;
        }

        var connection = _session.Connection;
        var timestamp = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        await using var transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);
        try
        {
            await using var insertVoucher = connection.CreateCommand();
            insertVoucher.Transaction = transaction;
            insertVoucher.CommandText =
                """
                INSERT INTO vouchers (
                    id, type, number, date, narration, reference, flow_run_id,
                    reversal_of_id, is_reversal, is_reversed, created_at)
                VALUES (
                    @id, @type, @number, @date, @narration, @reference, NULL,
                    NULL, 0, 0, @createdAt);
                """;
            var vId = insertVoucher.Parameters.Add("@id", SqliteType.Text);
            var vType = insertVoucher.Parameters.Add("@type", SqliteType.Text);
            var vNumber = insertVoucher.Parameters.Add("@number", SqliteType.Text);
            var vDate = insertVoucher.Parameters.Add("@date", SqliteType.Text);
            var vNarration = insertVoucher.Parameters.Add("@narration", SqliteType.Text);
            var vReference = insertVoucher.Parameters.Add("@reference", SqliteType.Text);
            var vCreatedAt = insertVoucher.Parameters.Add("@createdAt", SqliteType.Text);
            vCreatedAt.Value = timestamp;
            insertVoucher.Prepare();

            await using var insertLine = connection.CreateCommand();
            insertLine.Transaction = transaction;
            insertLine.CommandText =
                """
                INSERT INTO voucher_lines (
                    id, voucher_id, account_id, amount_minor, memo, sort_order,
                    currency_code, fx_rate)
                VALUES (
                    @id, @voucherId, @accountId, @amountMinor, @memo, @sortOrder,
                    @currencyCode, NULL);
                """;
            var lId = insertLine.Parameters.Add("@id", SqliteType.Text);
            var lVoucherId = insertLine.Parameters.Add("@voucherId", SqliteType.Text);
            var lAccountId = insertLine.Parameters.Add("@accountId", SqliteType.Text);
            var lAmount = insertLine.Parameters.Add("@amountMinor", SqliteType.Integer);
            var lMemo = insertLine.Parameters.Add("@memo", SqliteType.Text);
            var lSortOrder = insertLine.Parameters.Add("@sortOrder", SqliteType.Integer);
            var lCurrency = insertLine.Parameters.Add("@currencyCode", SqliteType.Text);
            lCurrency.Value = _session.Settings.Currency;
            insertLine.Prepare();

            foreach (var draft in drafts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var type = draft.Type;
                var prefix = VoucherNumbering.PrefixFor(type, isReversal: false);
                var fiscalYear = FiscalYear.Label(draft.Date, _session.Settings.FiscalYearStartMonth);
                var sequence = NextSequence(prefix, fiscalYear);
                var voucherId = Guid.NewGuid();
                var voucherKey = voucherId.ToString("N", CultureInfo.InvariantCulture);

                vId.Value = voucherKey;
                vType.Value = type.ToString();
                vNumber.Value = VoucherNumbering.Format(prefix, fiscalYear, sequence);
                vDate.Value = draft.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                vNarration.Value = (object?)draft.Narration ?? DBNull.Value;
                vReference.Value = (object?)draft.Reference ?? DBNull.Value;
                await insertVoucher.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

                for (var index = 0; index < draft.Lines.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var line = draft.Lines[index];
                    lId.Value = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
                    lVoucherId.Value = voucherKey;
                    lAccountId.Value = line.AccountId.ToString("N", CultureInfo.InvariantCulture);
                    lAmount.Value = line.AmountMinor;
                    lMemo.Value = (object?)line.Memo ?? DBNull.Value;
                    lSortOrder.Value = index;
                    await insertLine.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction).ConfigureAwait(false);
            throw;
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        EnsurePrepared();
        var connection = _session.Connection;
        await using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: false))
        {
            try
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText =
                    """
                    INSERT INTO number_sequences (prefix, fiscal_year, next_value)
                    VALUES (@prefix, @fiscalYear, @nextValue)
                    ON CONFLICT(prefix, fiscal_year) DO UPDATE SET next_value = excluded.next_value;
                    """;
                var prefix = command.Parameters.Add("@prefix", SqliteType.Text);
                var fiscalYear = command.Parameters.Add("@fiscalYear", SqliteType.Integer);
                var nextValue = command.Parameters.Add("@nextValue", SqliteType.Integer);
                command.Prepare();
                foreach (var pair in _nextSequences)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    prefix.Value = pair.Key.Prefix;
                    fiscalYear.Value = pair.Key.FiscalYear;
                    nextValue.Value = pair.Value;
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await RollbackQuietlyAsync(transaction).ConfigureAwait(false);
                throw;
            }
        }

        await ExecuteBatchAsync(connection, string.Join("\n", CreateIndexStatements), cancellationToken);
        await ExecuteBatchAsync(
            connection,
            """
            PRAGMA wal_checkpoint(TRUNCATE);
            PRAGMA journal_mode=DELETE;
            PRAGMA synchronous=FULL;
            """,
            cancellationToken);
    }

    private async Task LoadSequencesAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        _nextSequences.Clear();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT prefix, fiscal_year, next_value FROM number_sequences;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _nextSequences[(reader.GetString(0), reader.GetInt32(1))] = reader.GetInt32(2);
        }
    }

    private int NextSequence(string prefix, int fiscalYear)
    {
        var key = (prefix, fiscalYear);
        var next = _nextSequences.TryGetValue(key, out var stored) ? stored : 1;
        _nextSequences[key] = next + 1;
        return next;
    }

    private void EnsurePrepared()
    {
        if (!_prepared)
        {
            throw new InvalidOperationException("PrepareAsync must be called before bulk writes.");
        }
    }

    private static async Task ExecuteBatchAsync(
        SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task RollbackQuietlyAsync(SqliteTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // The transaction was already completed or disposed.
        }
    }
}
