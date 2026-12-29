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

        // Report configuration added later defaults to the legacy full-detail view.
        Assert.False(loaded.TrialBalanceHideZeroRows);
        Assert.True(loaded.TrialBalanceShowOpening);
        Assert.True(loaded.TrialBalanceShowPeriodDrCr);
        Assert.False(loaded.TrialBalanceShowNet);
        Assert.True(loaded.TrialBalanceShowClosing);
        Assert.False(loaded.TrialBalanceLedgerWise);
        Assert.False(loaded.ProfitAndLossHideZeroRows);
        Assert.False(loaded.ProfitAndLossShowCommonSize);
        Assert.False(loaded.BalanceSheetHideZeroRows);
        Assert.False(loaded.BalanceSheetShowCommonSize);
    }

    [Fact]
    public async Task Report_configuration_round_trips_per_book()
    {
        var store = NewStore();
        var bookPath = @"C:\books\configured.ledger";
        var saved = ReportPreferences.Default with
        {
            TrialBalanceHideZeroRows = true,
            TrialBalanceShowOpening = false,
            TrialBalanceShowPeriodDrCr = false,
            TrialBalanceShowNet = true,
            TrialBalanceShowClosing = true,
            TrialBalanceLedgerWise = true,
            ProfitAndLossHideZeroRows = true,
            ProfitAndLossShowCommonSize = true,
            BalanceSheetHideZeroRows = true,
            BalanceSheetShowCommonSize = true,
        };

        await store.SaveAsync(bookPath, saved);
        var loaded = await store.LoadAsync(bookPath);

        Assert.Equal(saved, loaded);
    }

    [Fact]
    public async Task Update_preserves_other_report_configuration_fields()
    {
        var store = NewStore();
        var bookPath = @"C:\books\shared.ledger";

        await store.UpdateAsync(
            bookPath,
            p => p with
            {
                TrialBalanceHideZeroRows = true,
                TrialBalanceShowNet = true,
                ProfitAndLossShowCommonSize = true,
                BalanceSheetHideZeroRows = true,
            });
        await store.UpdateAsync(
            bookPath,
            p => p with
            {
                TrialBalanceLedgerWise = true,
                BalanceSheetShowCommonSize = true,
            });

        var loaded = await store.LoadAsync(bookPath);
        Assert.True(loaded.TrialBalanceHideZeroRows);
        Assert.True(loaded.TrialBalanceShowNet);
        Assert.True(loaded.TrialBalanceLedgerWise);
        Assert.True(loaded.ProfitAndLossShowCommonSize);
        Assert.True(loaded.BalanceSheetHideZeroRows);
        Assert.True(loaded.BalanceSheetShowCommonSize);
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

    [Fact]
    public async Task Legacy_preferences_without_saved_views_load_empty()
    {
        var bookPath = @"C:\books\legacy-views.ledger";
        var filePath = NewStorePath();
        var legacy = new Dictionary<string, object>
        {
            [bookPath] = new Dictionary<string, object>
            {
                ["TrialBalancePreset"] = (int)DatePreset.ThisMonth,
                ["TrialBalanceHideZeroRows"] = true,
            },
        };
        await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(legacy));
        var store = new ReportPreferencesStore(filePath);

        var loaded = await store.LoadAsync(bookPath);

        Assert.NotNull(loaded.SavedViews);
        Assert.Empty(loaded.SavedViews);
        Assert.True(loaded.TrialBalanceHideZeroRows);
    }

    [Fact]
    public async Task Null_saved_views_in_json_normalize_to_empty()
    {
        var bookPath = @"C:\books\null-views.ledger";
        var filePath = NewStorePath();
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            [bookPath] = new Dictionary<string, object?>
            {
                ["SavedViews"] = null,
            },
        });
        await File.WriteAllTextAsync(filePath, json);
        var store = new ReportPreferencesStore(filePath);

        var loaded = await store.LoadAsync(bookPath);

        Assert.NotNull(loaded.SavedViews);
        Assert.Empty(loaded.SavedViews);
    }

    [Fact]
    public async Task Null_saved_view_entries_are_dropped_on_load()
    {
        var bookPath = @"C:\books\null-entry-views.ledger";
        var filePath = NewStorePath();
        var valid = new SavedReportView
        {
            Id = Guid.NewGuid(),
            Name = "Valid view",
            ReportTag = SavedReportViewTags.TrialBalance,
        };
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            [bookPath] = new Dictionary<string, object?>
            {
                ["SavedViews"] = new object?[] { null, valid },
            },
        });
        await File.WriteAllTextAsync(filePath, json);
        var store = new ReportPreferencesStore(filePath);

        var loaded = await store.LoadAsync(bookPath);

        var view = Assert.Single(loaded.SavedViews);
        Assert.Equal(valid.Id, view.Id);
        Assert.Equal("Valid view", view.Name);
        Assert.Single(SavedReportViews.ForReport(loaded.SavedViews, SavedReportViewTags.TrialBalance));
    }

    [Fact]
    public async Task Corrupt_preferences_file_falls_back_to_defaults_with_empty_saved_views()
    {
        var filePath = NewStorePath();
        await File.WriteAllTextAsync(filePath, "{ not valid json");
        var store = new ReportPreferencesStore(filePath);

        var loaded = await store.LoadAsync(@"C:\books\corrupt.ledger");

        Assert.Equal(ReportPreferences.Default, loaded);
        Assert.Empty(loaded.SavedViews);
    }

    [Fact]
    public async Task Saved_views_round_trip_per_book_and_stay_isolated()
    {
        var filePath = NewStorePath();
        var store = new ReportPreferencesStore(filePath);
        var alphaPath = @"C:\books\alpha-views.ledger";
        var betaPath = @"C:\books\beta-views.ledger";
        var timestamp = new DateTimeOffset(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);

        var tbView = new SavedReportView
        {
            Id = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000101"),
            Name = "GST Review",
            ReportTag = SavedReportViewTags.TrialBalance,
            CreatedAtUtc = timestamp,
            Preset = (int)DatePreset.Custom,
            CustomStart = new DateOnly(2026, 4, 1),
            CustomEnd = new DateOnly(2026, 6, 30),
            SortIndex = 2,
            HideZeroRows = true,
            ShowOpening = false,
            ShowPeriodDrCr = true,
            ShowNet = true,
            ShowClosing = true,
            LedgerWise = true,
        };
        var plView = new SavedReportView
        {
            Id = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000102"),
            Name = "Common Size FY",
            ReportTag = SavedReportViewTags.ProfitAndLoss,
            CreatedAtUtc = timestamp,
            Preset = (int)DatePreset.ThisFiscalYear,
            SortIndex = 3,
            HideZeroRows = true,
            ShowCommonSize = true,
        };
        var bsView = new SavedReportView
        {
            Id = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000103"),
            Name = "Year End Snapshot",
            ReportTag = SavedReportViewTags.BalanceSheet,
            CreatedAtUtc = timestamp,
            AsOf = new DateOnly(2026, 3, 31),
            SortIndex = 1,
            HideZeroRows = true,
            ShowCommonSize = true,
        };

        await store.UpdateAsync(alphaPath, p => p with { SavedViews = [tbView, plView, bsView] });

        var alpha = await store.LoadAsync(alphaPath);
        var beta = await store.LoadAsync(betaPath);

        Assert.Equal([tbView, plView, bsView], alpha.SavedViews);
        Assert.Empty(beta.SavedViews);

        // Reload from a fresh store instance to prove JSON round-trip.
        var reloaded = await new ReportPreferencesStore(filePath).LoadAsync(alphaPath);
        Assert.Equal([tbView, plView, bsView], reloaded.SavedViews);
    }

    [Fact]
    public void Saved_view_upsert_overwrites_same_name_within_same_report_only()
    {
        var originalId = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000201");
        var first = new SavedReportView
        {
            Id = originalId,
            Name = "Monthly Review",
            ReportTag = SavedReportViewTags.TrialBalance,
            Preset = (int)DatePreset.ThisMonth,
            HideZeroRows = false,
        };
        var otherReport = new SavedReportView
        {
            Id = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000202"),
            Name = "Monthly Review",
            ReportTag = SavedReportViewTags.ProfitAndLoss,
            Preset = (int)DatePreset.ThisFiscalYear,
        };

        var r1 = SavedReportViews.Upsert([], first);
        Assert.True(r1.Succeeded);
        Assert.False(r1.Overwritten);

        var r2 = SavedReportViews.Upsert(r1.Updated, otherReport);
        Assert.True(r2.Succeeded);
        Assert.False(r2.Overwritten);
        Assert.Equal(2, r2.Updated.Count);

        var replacement = first with
        {
            Id = Guid.NewGuid(),
            Name = "  monthly review  ",
            HideZeroRows = true,
            LedgerWise = true,
        };
        var r3 = SavedReportViews.Upsert(r2.Updated, replacement);
        Assert.True(r3.Succeeded);
        Assert.True(r3.Overwritten);
        Assert.Equal(2, r3.Updated.Count);
        Assert.Equal(originalId, r3.Saved!.Id);
        Assert.Equal("monthly review", r3.Saved.Name);
        Assert.True(r3.Saved.HideZeroRows);
        Assert.True(r3.Saved.LedgerWise);
    }

    [Fact]
    public void Saved_view_delete_requires_matching_id_and_report_tag()
    {
        var tbId = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000301");
        var plId = Guid.Parse("018f3a2b-7c9d-7000-8000-000000000302");
        IReadOnlyList<SavedReportView> views =
        [
            new() { Id = tbId, Name = "TB", ReportTag = SavedReportViewTags.TrialBalance },
            new() { Id = plId, Name = "PL", ReportTag = SavedReportViewTags.ProfitAndLoss },
        ];

        var wrongTag = SavedReportViews.Remove(views, tbId, SavedReportViewTags.ProfitAndLoss);
        Assert.False(wrongTag.Removed);
        Assert.Equal(2, wrongTag.Updated.Count);

        var match = SavedReportViews.Remove(views, tbId, SavedReportViewTags.TrialBalance);
        Assert.True(match.Removed);
        Assert.Single(match.Updated);
        Assert.Equal(plId, match.Updated[0].Id);
    }

    [Fact]
    public void Saved_view_validation_and_capacity_limit_are_enforced()
    {
        Assert.NotNull(SavedReportViews.ValidateName(""));
        Assert.NotNull(SavedReportViews.ValidateName("   "));
        Assert.NotNull(SavedReportViews.ValidateName(new string('a', SavedReportViews.MaxNameLength + 1)));
        Assert.Null(SavedReportViews.ValidateName("  Valid Name  "));

        var list = new List<SavedReportView>();
        for (var i = 0; i < SavedReportViews.MaxViewsPerBook; i++)
        {
            var added = SavedReportViews.Upsert(
                list,
                new SavedReportView
                {
                    Name = $"View {i:00}",
                    ReportTag = SavedReportViewTags.TrialBalance,
                });
            Assert.True(added.Succeeded);
            list = [.. added.Updated];
        }

        var overflow = SavedReportViews.Upsert(
            list,
            new SavedReportView
            {
                Name = "One too many",
                ReportTag = SavedReportViewTags.TrialBalance,
            });
        Assert.False(overflow.Succeeded);
        Assert.NotNull(overflow.Error);

        var overwriteAtCap = SavedReportViews.Upsert(
            list,
            new SavedReportView
            {
                Name = "View 00",
                ReportTag = SavedReportViewTags.TrialBalance,
                HideZeroRows = true,
            });
        Assert.True(overwriteAtCap.Succeeded);
        Assert.True(overwriteAtCap.Overwritten);
        Assert.Equal(SavedReportViews.MaxViewsPerBook, overwriteAtCap.Updated.Count);
    }

    [Fact]
    public void Saved_view_for_report_filters_sorts_and_guards_apply()
    {
        var views = new SavedReportView[]
        {
            new() { Id = Guid.NewGuid(), Name = "zeta", ReportTag = SavedReportViewTags.TrialBalance },
            new() { Id = Guid.NewGuid(), Name = "Alpha", ReportTag = SavedReportViewTags.TrialBalance },
            new() { Id = Guid.NewGuid(), Name = "Middle", ReportTag = SavedReportViewTags.BalanceSheet },
        };

        var tbViews = SavedReportViews.ForReport(views, SavedReportViewTags.TrialBalance);
        Assert.Equal(["Alpha", "zeta"], tbViews.Select(v => v.Name).ToArray());

        Assert.True(SavedReportViews.CanApply(tbViews[0], SavedReportViewTags.TrialBalance));
        Assert.False(SavedReportViews.CanApply(tbViews[0], SavedReportViewTags.BalanceSheet));
        Assert.False(SavedReportViews.CanApply(null, SavedReportViewTags.TrialBalance));

        Assert.True(SavedReportViews.IsCustomWindowValid(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)));
        Assert.False(SavedReportViews.IsCustomWindowValid(new DateOnly(2026, 5, 1), new DateOnly(2026, 4, 30)));
        Assert.False(SavedReportViews.IsCustomWindowValid(default(DateOnly), new DateOnly(2026, 4, 30)));
        Assert.True(SavedReportViews.IsAsOfValid(new DateOnly(2026, 3, 31)));
        Assert.False(SavedReportViews.IsAsOfValid(null));
        Assert.False(SavedReportViews.IsAsOfValid(default(DateOnly)));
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
