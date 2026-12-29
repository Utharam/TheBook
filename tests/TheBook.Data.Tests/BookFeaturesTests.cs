using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Data.Audit;

namespace TheBook.Data.Tests;

public sealed class BookFeaturesTests : PostingTestBase
{
    [Fact]
    public async Task Get_returns_defaults_when_table_is_empty()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new BookFeaturesRepository(session);

        var features = await repository.GetAsync();

        Assert.Equal(BookFeatures.Default, features);
        Assert.True(features.SalesPurchaseEnabled);
        Assert.False(features.FxEnabled);
        Assert.False(features.CostCentresEnabled);
        Assert.False(features.BillByBillEnabled);
        Assert.Null(features.FxGainLossAccountId);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));
    }

    [Fact]
    public async Task Get_merges_stored_keys_over_defaults()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        session.Connection.Execute(
            """
            INSERT INTO book_features (key, value_json, updated_at)
            VALUES ('fx_enabled', 'true', '2026-01-01T00:00:00.0000000+00:00');
            INSERT INTO book_features (key, value_json, updated_at)
            VALUES ('sales_purchase_enabled', '"not-a-bool"', '2026-01-01T00:00:00.0000000+00:00');
            """);

        var features = await new BookFeaturesRepository(session).GetAsync();

        Assert.True(features.FxEnabled);
        Assert.True(features.SalesPurchaseEnabled);
        Assert.False(features.CostCentresEnabled);
        Assert.False(features.BillByBillEnabled);
        Assert.Null(features.FxGainLossAccountId);
    }

    [Fact]
    public async Task Set_persists_changed_keys_and_appends_audit_event()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new BookFeaturesRepository(session);
        var accountId = Guid.NewGuid();
        var target = new BookFeatures(
            SalesPurchaseEnabled: false,
            FxEnabled: true,
            CostCentresEnabled: true,
            BillByBillEnabled: true,
            FxGainLossAccountId: accountId);

        var saved = await repository.SetAsync(target);

        Assert.Equal(target, saved);
        Assert.Equal(target, await repository.GetAsync());

        var rows = session.Connection.Query<FeatureRow>(
            "SELECT key, value_json, updated_at FROM book_features ORDER BY key;").ToList();
        Assert.Equal(5, rows.Count);
        Assert.Contains(rows, row => row.key == BookFeatureKeys.FxEnabled && row.value_json == "true");
        Assert.Contains(rows, row => row.key == BookFeatureKeys.FxGainLossAccountId
            && row.value_json == $"\"{accountId}\"");
        Assert.All(rows, row => Assert.True(
            DateTimeOffset.TryParse(
                row.updated_at, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out _)));

        var events = await new AuditEventRepository(session).GetRecentAsync();
        var featureEvent = Assert.Single(events);
        Assert.Equal(AuditEventTypes.FeatureToggled, featureEvent.EventType);
        Assert.Equal(AuditEntityTypes.BookFeatures, featureEvent.EntityType);
        Assert.Contains(BookFeatureKeys.FxEnabled, featureEvent.Summary, StringComparison.Ordinal);
        Assert.NotNull(featureEvent.DetailsJson);
        using var details = JsonDocument.Parse(featureEvent.DetailsJson!);
        var changes = details.RootElement.GetProperty("changes");
        Assert.Equal(5, changes.GetArrayLength());
    }

    [Fact]
    public async Task Update_writes_only_changed_keys()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new BookFeaturesRepository(session);
        var first = await repository.SetAsync(BookFeatures.Default with { FxEnabled = true });
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));

        var second = await repository.UpdateAsync(first with { CostCentresEnabled = true });

        Assert.True(second.FxEnabled);
        Assert.True(second.CostCentresEnabled);
        Assert.True(second.SalesPurchaseEnabled);
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));
        Assert.Equal(second, await repository.GetAsync());
        var events = await new AuditEventRepository(session).GetRecentAsync();
        Assert.Equal(2, events.Count);
        Assert.Contains(BookFeatureKeys.CostCentresEnabled, events[0].Summary, StringComparison.Ordinal);
        Assert.Contains(BookFeatureKeys.FxEnabled, events[1].Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_defaults_on_empty_book_writes_no_rows_or_events()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new BookFeaturesRepository(session);

        var saved = await repository.SetAsync(BookFeatures.Default);

        Assert.Equal(BookFeatures.Default, saved);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Audit_failure_rolls_back_feature_update_atomically()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new BookFeaturesRepository(session);
        await repository.SetAsync(BookFeatures.Default with { FxEnabled = true });

        session.Connection.Execute(
            """
            CREATE TRIGGER trg_fail_audit_insert
            BEFORE INSERT ON audit_events
            BEGIN
              SELECT RAISE(ABORT, 'audit write failed');
            END;
            """);

        await Assert.ThrowsAsync<SqliteException>(() => repository.SetAsync(
            BookFeatures.Default with { FxEnabled = true, CostCentresEnabled = true }));

        var features = await repository.GetAsync();
        Assert.True(features.FxEnabled);
        Assert.False(features.CostCentresEnabled);
        Assert.True(features.SalesPurchaseEnabled);
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM book_features WHERE key = 'cost_centres_enabled';"));
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Audit_failure_on_first_save_leaves_book_features_empty()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new BookFeaturesRepository(session);
        session.Connection.Execute(
            """
            CREATE TRIGGER trg_fail_audit_insert
            BEFORE INSERT ON audit_events
            BEGIN
              SELECT RAISE(ABORT, 'audit write failed');
            END;
            """);

        await Assert.ThrowsAsync<SqliteException>(
            () => repository.SetAsync(BookFeatures.Default with { FxEnabled = true }));

        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM book_features;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
        Assert.Equal(BookFeatures.Default, await repository.GetAsync());
    }

    [Fact]
    public async Task Toggling_features_does_not_change_vouchers_lines_or_balances()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var posted = await new PostingService(session).PostManualAsync(
            Draft(-1000, 1000, new DateOnly(2026, 4, 2)));
        Assert.True(posted.Success, string.Join(" ", posted.Errors));

        var beforeVouchers = session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;");
        var beforeLines = session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;");
        var beforeSum = session.Connection.ExecuteScalar<long>("SELECT SUM(amount_minor) FROM voucher_lines;");
        var beforeVoucherId = posted.Voucher!.Id;

        await new BookFeaturesRepository(session).SetAsync(new BookFeatures(
            SalesPurchaseEnabled: false,
            FxEnabled: true,
            CostCentresEnabled: true,
            BillByBillEnabled: true));

        Assert.Equal(beforeVouchers, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(beforeLines, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;"));
        Assert.Equal(beforeSum, session.Connection.ExecuteScalar<long>("SELECT SUM(amount_minor) FROM voucher_lines;"));
        var reloaded = await new VoucherRepository(session).GetAsync(beforeVoucherId);
        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded!.Lines.Count);
        Assert.Equal(-1000, reloaded.Lines[0].AmountMinor);
        Assert.Equal(1000, reloaded.Lines[1].AmountMinor);
    }

    private sealed record FeatureRow(string key, string value_json, string updated_at);
}
