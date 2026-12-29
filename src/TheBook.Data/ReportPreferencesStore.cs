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
            _cache = await JsonSerializer.DeserializeAsync<Dictionary<string, ReportPreferences>>(
                stream,
                SerializerOptions,
                cancellationToken)
                ?? new Dictionary<string, ReportPreferences>(StringComparer.OrdinalIgnoreCase);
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
