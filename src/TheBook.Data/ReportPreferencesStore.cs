using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheBook.Data;

/// <summary>
/// What one report screen remembers for one book. Presets are <see cref="Core.DatePreset"/>
/// indexes; custom windows carry the caller's dates. Kept in local app settings, never in
/// the .ledger file.
/// </summary>
public sealed record ReportPreferences
{
    public static readonly ReportPreferences Default = new();

    public int DaybookPreset { get; init; } = (int)Core.DatePreset.ThisMonth;

    public DateOnly? DaybookCustomStart { get; init; }

    public DateOnly? DaybookCustomEnd { get; init; }

    /// <summary>Voucher-type filter index; 0 means all types.</summary>
    public int DaybookType { get; init; }

    public int LedgerPreset { get; init; } = (int)Core.DatePreset.ThisMonth;

    public DateOnly? LedgerCustomStart { get; init; }

    public DateOnly? LedgerCustomEnd { get; init; }

    public Guid? LedgerAccountId { get; init; }

    public int TrialBalancePreset { get; init; } = (int)Core.DatePreset.ThisFiscalYear;

    public DateOnly? TrialBalanceCustomStart { get; init; }

    public DateOnly? TrialBalanceCustomEnd { get; init; }

    /// <summary>Chart-of-accounts groups left expanded on the trial balance.</summary>
    public IReadOnlyList<Guid> TrialBalanceExpandedAccounts { get; init; } = [];

    /// <summary>Hides trial-balance rows whose opening, movement, and closing values are all zero.</summary>
    public bool TrialBalanceHideZeroRows { get; init; }

    /// <summary>Shows the opening-balance column on the trial balance.</summary>
    public bool TrialBalanceShowOpening { get; init; } = true;

    /// <summary>Shows the period debit and credit columns on the trial balance.</summary>
    public bool TrialBalanceShowPeriodDrCr { get; init; } = true;

    /// <summary>Shows the period net (debit minus credit) column on the trial balance.</summary>
    public bool TrialBalanceShowNet { get; init; }

    /// <summary>Shows the closing-balance column on the trial balance.</summary>
    public bool TrialBalanceShowClosing { get; init; } = true;

    /// <summary>Uses the flat ledger-wise posting-account view instead of the grouped tree.</summary>
    public bool TrialBalanceLedgerWise { get; init; }

    public int ProfitAndLossPreset { get; init; } = (int)Core.DatePreset.ThisFiscalYear;

    public DateOnly? ProfitAndLossCustomStart { get; init; }

    public DateOnly? ProfitAndLossCustomEnd { get; init; }

    /// <summary>Chart-of-accounts groups left expanded on the profit and loss.</summary>
    public IReadOnlyList<Guid> ProfitAndLossExpandedAccounts { get; init; } = [];

    /// <summary>Hides profit-and-loss rows with a zero amount and prunes empty groups.</summary>
    public bool ProfitAndLossHideZeroRows { get; init; }

    /// <summary>Shows the common-size percentage-of-revenue column on the profit and loss.</summary>
    public bool ProfitAndLossShowCommonSize { get; init; }

    /// <summary>The balance sheet's as-of date; null means today.</summary>
    public DateOnly? BalanceSheetAsOf { get; init; }

    /// <summary>Balance-sheet sections and groups left expanded.</summary>
    public IReadOnlyList<Guid> BalanceSheetExpandedAccounts { get; init; } = [];

    /// <summary>Hides balance-sheet rows with a zero balance and prunes empty sections/groups.</summary>
    public bool BalanceSheetHideZeroRows { get; init; }

    /// <summary>Shows the common-size percentage-of-total-assets column on the balance sheet.</summary>
    public bool BalanceSheetShowCommonSize { get; init; }

    /// <summary>User-saved report views for this book across Trial Balance, P&amp;L, and Balance Sheet.</summary>
    public IReadOnlyList<SavedReportView> SavedViews { get; init; } = [];
}

/// <summary>Report identifiers stored on <see cref="SavedReportView.ReportTag"/>.</summary>
public static class SavedReportViewTags
{
    public const string TrialBalance = "TrialBalance";
    public const string ProfitAndLoss = "ProfitAndLoss";
    public const string BalanceSheet = "BalanceSheet";

    public static bool IsValid(string? tag) =>
        tag is TrialBalance or ProfitAndLoss or BalanceSheet;
}

/// <summary>
/// A named snapshot of one report screen's period (or as-of date), F12 display
/// options, and sort choice. Find text is intentionally session-only and not
/// stored. Kept in local app settings alongside <see cref="ReportPreferences"/>,
/// never in the .ledger file.
/// </summary>
public sealed record SavedReportView
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string ReportTag { get; init; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary><see cref="Core.DatePreset"/> index for period-based reports (Trial Balance / P&amp;L).</summary>
    public int Preset { get; init; } = (int)Core.DatePreset.ThisFiscalYear;

    public DateOnly? CustomStart { get; init; }

    public DateOnly? CustomEnd { get; init; }

    /// <summary>As-of date for the balance sheet.</summary>
    public DateOnly? AsOf { get; init; }

    /// <summary>Sort mode index (see <c>ReportSortMode</c>).</summary>
    public int SortIndex { get; init; }

    public bool HideZeroRows { get; init; }

    public bool ShowOpening { get; init; } = true;

    public bool ShowPeriodDrCr { get; init; } = true;

    public bool ShowNet { get; init; }

    public bool ShowClosing { get; init; } = true;

    public bool LedgerWise { get; init; }

    public bool ShowCommonSize { get; init; }
}

/// <summary>Result of inserting or replacing a <see cref="SavedReportView"/>.</summary>
public sealed record SavedViewUpsertResult(
    bool Succeeded,
    string? Error,
    SavedReportView? Saved,
    bool Overwritten,
    IReadOnlyList<SavedReportView> Updated);

/// <summary>
/// Pure validation, filtering, ordering, and mutation helpers for
/// <see cref="ReportPreferences.SavedViews"/>.
/// </summary>
public static class SavedReportViews
{
    public const int MaxViewsPerBook = 50;
    public const int MaxNameLength = 60;

    public static string NormalizeName(string? name) => name?.Trim() ?? string.Empty;

    /// <summary>Returns a user-facing validation error message, or null when valid.</summary>
    public static string? ValidateName(string? name)
    {
        var trimmed = NormalizeName(name);
        if (trimmed.Length == 0)
        {
            return "Enter a name for this view.";
        }

        if (trimmed.Length > MaxNameLength)
        {
            return $"View name must be {MaxNameLength} characters or fewer.";
        }

        return null;
    }

    /// <summary>True when the view exists and belongs to <paramref name="expectedReportTag"/>.</summary>
    public static bool CanApply(SavedReportView? view, string expectedReportTag) =>
        view is not null &&
        SavedReportViewTags.IsValid(expectedReportTag) &&
        string.Equals(view.ReportTag, expectedReportTag, StringComparison.Ordinal);

    /// <summary>Returns saved views for one report ordered by name (case-insensitive).</summary>
    public static IReadOnlyList<SavedReportView> ForReport(
        IReadOnlyList<SavedReportView>? views,
        string reportTag)
    {
        if (views is null || views.Count == 0 || !SavedReportViewTags.IsValid(reportTag))
        {
            return [];
        }

        return views
            .Where(view =>
                view is not null &&
                string.Equals(view.ReportTag, reportTag, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(view.Name))
            .OrderBy(view => NormalizeName(view.Name), StringComparer.OrdinalIgnoreCase)
            .ThenBy(view => NormalizeName(view.Name), StringComparer.Ordinal)
            .ThenBy(view => view.CreatedAtUtc)
            .ThenBy(view => view.Id)
            .ToList();
    }

    /// <summary>Finds an existing view with the same trimmed name (case-insensitive) for one report.</summary>
    public static SavedReportView? FindByName(
        IReadOnlyList<SavedReportView>? views,
        string reportTag,
        string? name)
    {
        var normalized = NormalizeName(name);
        if (views is null || normalized.Length == 0 || !SavedReportViewTags.IsValid(reportTag))
        {
            return null;
        }

        return views.FirstOrDefault(view =>
            view is not null &&
            string.Equals(view.ReportTag, reportTag, StringComparison.Ordinal) &&
            string.Equals(NormalizeName(view.Name), normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>True when <paramref name="start"/> and <paramref name="end"/> form a valid inclusive window.</summary>
    public static bool IsCustomWindowValid(DateOnly? start, DateOnly? end) =>
        start is { } s && end is { } e &&
        !IsUnset(s) && !IsUnset(e) &&
        s <= e;

    /// <summary>True when <paramref name="asOf"/> is a concrete, non-sentinel date.</summary>
    public static bool IsAsOfValid(DateOnly? asOf) =>
        asOf is { } d && !IsUnset(d);

    /// <summary>
    /// Inserts a new saved view or replaces an existing view with the same
    /// report tag and trimmed name (case-insensitive). Enforces
    /// <see cref="MaxViewsPerBook"/> for new views while still permitting
    /// overwrites at capacity.
    /// </summary>
    public static SavedViewUpsertResult Upsert(
        IReadOnlyList<SavedReportView>? existing,
        SavedReportView candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        var current = (existing ?? []).Where(v => v is not null).ToList();
        if (!SavedReportViewTags.IsValid(candidate.ReportTag))
        {
            return new SavedViewUpsertResult(false, "Unknown report type for saved view.", null, false, current);
        }

        var nameError = ValidateName(candidate.Name);
        if (nameError is not null)
        {
            return new SavedViewUpsertResult(false, nameError, null, false, current);
        }

        var normalizedName = NormalizeName(candidate.Name);
        var matchIndex = current.FindIndex(view =>
            string.Equals(view.ReportTag, candidate.ReportTag, StringComparison.Ordinal) &&
            string.Equals(NormalizeName(view.Name), normalizedName, StringComparison.OrdinalIgnoreCase));

        if (matchIndex >= 0)
        {
            var existingId = current[matchIndex].Id == Guid.Empty ? Guid.NewGuid() : current[matchIndex].Id;
            var replaced = candidate with
            {
                Id = existingId,
                Name = normalizedName,
                CreatedAtUtc = candidate.CreatedAtUtc == default ? DateTimeOffset.UtcNow : candidate.CreatedAtUtc,
            };
            current[matchIndex] = replaced;
            return new SavedViewUpsertResult(true, null, replaced, true, current);
        }

        if (current.Count >= MaxViewsPerBook)
        {
            return new SavedViewUpsertResult(
                false,
                $"You can save up to {MaxViewsPerBook} views per book. Delete an unused view first.",
                null,
                false,
                current);
        }

        var created = candidate with
        {
            Id = candidate.Id == Guid.Empty ? Guid.NewGuid() : candidate.Id,
            Name = normalizedName,
            CreatedAtUtc = candidate.CreatedAtUtc == default ? DateTimeOffset.UtcNow : candidate.CreatedAtUtc,
        };
        current.Add(created);
        return new SavedViewUpsertResult(true, null, created, false, current);
    }

    /// <summary>
    /// Removes the saved view matching both <paramref name="id"/> and
    /// <paramref name="reportTag"/>.
    /// </summary>
    public static (bool Removed, IReadOnlyList<SavedReportView> Updated) Remove(
        IReadOnlyList<SavedReportView>? existing,
        Guid id,
        string reportTag)
    {
        var current = (existing ?? []).Where(v => v is not null).ToList();
        if (id == Guid.Empty || !SavedReportViewTags.IsValid(reportTag))
        {
            return (false, current);
        }

        var index = current.FindIndex(view =>
            view.Id == id &&
            string.Equals(view.ReportTag, reportTag, StringComparison.Ordinal));
        if (index < 0)
        {
            return (false, current);
        }

        current.RemoveAt(index);
        return (true, current);
    }

    private static bool IsUnset(DateOnly value) =>
        value == default || value == DateOnly.MinValue || value == DateOnly.MaxValue;
}

/// <summary>
/// Persists per-book report preferences as a JSON file keyed by book path.
/// The file location is supplied by the caller so the store stays testable and
/// free of user-profile assumptions, mirroring <see cref="RecentBooksStore"/>.
/// </summary>
public sealed class ReportPreferencesStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Dictionary<string, ReportPreferences>? _cache;

    public ReportPreferencesStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    /// <summary>
    /// Applies a mutation to the currently stored record for the book, so a
    /// screen never writes back a stale copy of the other screens' fields.
    /// </summary>
    public async Task UpdateAsync(
        string bookPath,
        Func<ReportPreferences, ReportPreferences> update,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookPath);
        ArgumentNullException.ThrowIfNull(update);

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await LoadCoreAsync(cancellationToken);
            _cache![Key(bookPath)] = update(_cache.GetValueOrDefault(Key(bookPath)) ?? ReportPreferences.Default);

            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = _filePath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                await using (var stream = File.Create(temp))
                {
                    await JsonSerializer.SerializeAsync(
                        stream,
                        _cache,
                        SerializerOptions,
                        cancellationToken);
                }

                File.Move(temp, _filePath, overwrite: true);
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveAsync(string bookPath, ReportPreferences preferences, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookPath);
        ArgumentNullException.ThrowIfNull(preferences);

        await UpdateAsync(bookPath, _ => preferences, cancellationToken);
    }

    public async Task<ReportPreferences> LoadAsync(string bookPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookPath);
        await _lock.WaitAsync(cancellationToken);
        try
        {
            await LoadCoreAsync(cancellationToken);
            return _cache!.GetValueOrDefault(Key(bookPath)) ?? ReportPreferences.Default;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Loads the file once; the cache is shared with updates under the lock.</summary>
    private async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return;
        }

        if (!File.Exists(_filePath))
        {
            _cache = new Dictionary<string, ReportPreferences>(StringComparer.OrdinalIgnoreCase);
            return;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var loaded = await JsonSerializer.DeserializeAsync<Dictionary<string, ReportPreferences>>(
                stream,
                SerializerOptions,
                cancellationToken);
            _cache = new Dictionary<string, ReportPreferences>(StringComparer.OrdinalIgnoreCase);
            if (loaded is not null)
            {
                foreach (var (key, value) in loaded)
                {
                    if (value is null)
                    {
                        continue;
                    }

                    var views = value.SavedViews is null
                        ? []
                        : value.SavedViews.Where(v => v is not null).ToList();
                    _cache[key] = value with { SavedViews = views };
                }
            }
        }
        catch (JsonException)
        {
            // App state is replaceable: a corrupt preferences file falls back to
            // defaults instead of breaking every report screen.
            _cache = new Dictionary<string, ReportPreferences>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // The original preferences file is still intact.
        }
    }

    private static string Key(string bookPath) => Path.GetFullPath(bookPath);
}
