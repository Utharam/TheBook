using System.Text.Json;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

/// <summary>
/// Report screens persist their date presets, filters, and expansion state in a
/// local JSON file keyed by book path — never inside the .ledger file.
/// </summary>
public sealed class ReportPreferencesStoreTests : IDisposable
{
    private readonly List<string> _directories = [];

    [Fact]
    public async Task A_book_without_saved_preferences_resolves_to_defaults()
    {
        var store = NewStore();

        var preferences = await store.LoadAsync(@"C:\books\unknown.ledger");

        Assert.Equal(ReportPreferences.Default, preferences);
    }

    [Fact]
    public async Task Saved_preferences_round_trip_per_book()
    {
        var store = NewStore();
        var bookPath = @"C:\books\alpha.ledger";
        var saved = new ReportPreferences
        {
            DaybookPreset = (int)DatePreset.Custom,
            DaybookCustomStart = new DateOnly(2026, 5, 1),
            DaybookCustomEnd = new DateOnly(2026, 5, 31),
            DaybookType = 3,
            LedgerPreset = (int)DatePreset.ThisFiscalYear,
            LedgerAccountId = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000001"),
            TrialBalancePreset = (int)DatePreset.AllTime,
            TrialBalanceExpandedAccounts = [Guid.Parse("018f3a2b-7c9d-7000-8000-000000000002")],
        };

        await store.SaveAsync(bookPath, saved);
        var loaded = await store.LoadAsync(bookPath);

        Assert.Equal(saved, loaded);
    }

    [Fact]
    public async Task Update_applies_to_the_currently_stored_record_not_a_stale_copy()
    {
        var store = NewStore();

        await store.UpdateAsync(@"C:\books\alpha.ledger", p => p with { DaybookType = 2 });
        await store.UpdateAsync(@"C:\books\alpha.ledger", p => p with { TrialBalancePreset = (int)DatePreset.AllTime });

        var alpha = await store.LoadAsync(@"C:\books\alpha.ledger");
        Assert.Equal(2, alpha.DaybookType);
        Assert.Equal((int)DatePreset.AllTime, alpha.TrialBalancePreset);
    }

    [Fact]
    public async Task Books_are_independent()
    {        var store = NewStore();

        await store.SaveAsync(
            @"C:\books\alpha.ledger",
            new ReportPreferences { DaybookType = 2 });
        await store.SaveAsync(
            @"C:\books\beta.ledger",
            new ReportPreferences { TrialBalancePreset = (int)DatePreset.AllTime });

        var alpha = await store.LoadAsync(@"C:\books\alpha.ledger");
        var beta = await store.LoadAsync(@"C:\books\beta.ledger");

        Assert.Equal(2, alpha.DaybookType);
        Assert.Equal((int)DatePreset.ThisFiscalYear, alpha.TrialBalancePreset);
        Assert.Equal(0, beta.DaybookType);
        Assert.Equal((int)DatePreset.AllTime, beta.TrialBalancePreset);
    }

    [Fact]
    public async Task Legacy_preferences_without_newer_fields_load_with_defaults()
    {
        var bookPath = @"C:\books\legacy.ledger";
        var filePath = NewStorePath();
        var expandedId = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000009");
        var legacy = new Dictionary<string, object>
        {
            [bookPath] = new Dictionary<string, object>
            {
                ["DaybookPreset"] = (int)DatePreset.AllTime,
                ["TrialBalancePreset"] = (int)DatePreset.Custom,
                ["TrialBalanceExpandedAccounts"] = new[] { expandedId },
            },
        };
        await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(legacy));
        var store = new ReportPreferencesStore(filePath);

        var loaded = await store.LoadAsync(bookPath);

        Assert.Equal((int)DatePreset.AllTime, loaded.DaybookPreset);
        Assert.Equal((int)DatePreset.ThisMonth, loaded.LedgerPreset);
        Assert.Equal((int)DatePreset.Custom, loaded.TrialBalancePreset);
        Assert.Equal([expandedId], loaded.TrialBalanceExpandedAccounts);
        Assert.Equal((int)DatePreset.ThisFiscalYear, loaded.ProfitAndLossPreset);
        Assert.Empty(loaded.ProfitAndLossExpandedAccounts);
        Assert.Null(loaded.BalanceSheetAsOf);
        Assert.Empty(loaded.BalanceSheetExpandedAccounts);
    }

    [Fact]
    public async Task Expanded_account_state_round_trips_for_all_reports()
    {
        var store = NewStore();
        var bookPath = @"C:\books\expanded.ledger";
        var trialBalanceGroup = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000011");
        var profitAndLossGroup = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000012");
        var balanceSheetSection = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000013");
        var balanceSheetGroup = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000014");
        var saved = ReportPreferences.Default with
        {
            TrialBalanceExpandedAccounts = [trialBalanceGroup],
            ProfitAndLossExpandedAccounts = [profitAndLossGroup],
            BalanceSheetExpandedAccounts = [balanceSheetSection, balanceSheetGroup],
            BalanceSheetAsOf = new DateOnly(2026, 12, 31),
        };

        await store.SaveAsync(bookPath, saved);
        var loaded = await store.LoadAsync(bookPath);

        Assert.Equal(saved.TrialBalanceExpandedAccounts, loaded.TrialBalanceExpandedAccounts);
        Assert.Equal(saved.ProfitAndLossExpandedAccounts, loaded.ProfitAndLossExpandedAccounts);
        Assert.Equal(saved.BalanceSheetExpandedAccounts, loaded.BalanceSheetExpandedAccounts);
        Assert.Equal(saved.BalanceSheetAsOf, loaded.BalanceSheetAsOf);
    }

    private string NewStorePath()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "thebook-prefs-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return Path.Combine(directory, "report-preferences.json");
    }

    private ReportPreferencesStore NewStore() => new(NewStorePath());

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
