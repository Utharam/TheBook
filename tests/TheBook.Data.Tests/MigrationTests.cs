using Dapper;
using TheBook.Data.Audit;

namespace TheBook.Data.Tests;

public sealed class MigrationTests : BookTest
{
    [Fact]
    public async Task Create_creates_all_tables_and_settings()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var tables = session.Connection.Query<string>(
            "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name").ToList();

        Assert.Contains("accounts", tables);
        Assert.Contains("vouchers", tables);
        Assert.Contains("voucher_lines", tables);
        Assert.Contains("flow_templates", tables);
        Assert.Contains("flow_runs", tables);
        Assert.Contains("audit_notes", tables);
        Assert.Contains("audit_events", tables);
        Assert.Contains("book_features", tables);
        Assert.Equal("USD", session.Settings.Currency);
    }

    [Fact]
    public async Task Create_applies_all_migrations_and_records_versions()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        Assert.Equal(3, MigrationRunner.CurrentVersion);
        Assert.Equal(3, session.Connection.ExecuteScalar<long>("PRAGMA user_version;"));

        var versions = session.Connection.Query<int>(
            "SELECT version FROM schema_migrations ORDER BY version;").ToList();
        Assert.Equal([1, 2, 3], versions);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM schema_migrations WHERE applied_at = '';"));

        var indexes = session.Connection.Query<string>(
            "SELECT name FROM sqlite_master WHERE type='index' ORDER BY name;").ToList();
        Assert.Contains("ix_audit_notes_account", indexes);
        Assert.Contains("ix_audit_notes_voucher", indexes);
        Assert.Contains("ix_audit_notes_date", indexes);
        Assert.Contains("ix_audit_events_occurred_at", indexes);
        Assert.Contains("ix_audit_events_entity", indexes);

        var noteColumns = session.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('audit_notes') ORDER BY cid;").ToList();
        Assert.Equal(
            [
                "id", "number", "date", "account_id", "voucher_id", "flow_run_id",
                "reason", "narrative", "created_at",
            ],
            noteColumns);

        var eventColumns = session.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('audit_events') ORDER BY cid;").ToList();
        Assert.Equal(
            [
                "id", "occurred_at", "event_type", "entity_type", "entity_id",
                "summary", "details_json",
            ],
            eventColumns);

        var featureColumns = session.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('book_features') ORDER BY cid;").ToList();
        Assert.Equal(["key", "value_json", "updated_at"], featureColumns);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));

        var lineColumns = session.Connection.Query<string>(
            "SELECT name FROM pragma_table_info('voucher_lines') ORDER BY cid;").ToList();
        Assert.Equal(
            [
                "id", "voucher_id", "account_id", "amount_minor", "memo", "sort_order",
                "currency_code", "fx_rate", "fx_amount_minor", "fx_scale",
            ],
            lineColumns);

        var lineTableSql = session.Connection.ExecuteScalar<string>(
            "SELECT sql FROM sqlite_master WHERE type='table' AND name='voucher_lines';");
        Assert.Contains("fx_scale BETWEEN 0 AND 4", lineTableSql ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reopening_a_current_book_does_not_reapply_migrations()
    {
        var path = TempBook();
        await using (var created = await BookSession.CreateAsync(path, Settings()))
        {
            await new AuditEventRepository(created).AppendAsync(
                "test_event", "test_entity", null, "First event");
        }

        await using var reopened = await BookSession.OpenAsync(path);

        Assert.Equal(3, await reopened.Connection.ExecuteScalarAsync<long>("PRAGMA user_version;"));
        Assert.Equal(3, await reopened.Connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM schema_migrations;"));
        Assert.Equal(1, await reopened.Connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM audit_events;"));
    }
}
