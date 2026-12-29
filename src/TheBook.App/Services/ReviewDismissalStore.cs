using System.Globalization;
using System.Text.Json;
using TheBook.Core.Audit;

namespace TheBook_App.Services;

/// <summary>
/// Persists Review-scan dismissals (and attestations, which resolve a finding
/// for the same snapshot) in a local JSON file keyed by book path. This is
/// app-local state only: dismissing or attesting a finding never writes to
/// the ledger, and the store can be deleted without affecting any book.
/// </summary>
public sealed class ReviewDismissalStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Dictionary<string, List<string>>? _cache;

    public ReviewDismissalStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    /// <summary>The deterministic per-finding key: kind, account, and relevant date.</summary>
    public static string KeyFor(ReviewFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var date = finding.RelevantDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{finding.Kind}:{finding.AccountId:N}:{date}");
    }

    /// <summary>Loads the dismissal keys stored for one book.</summary>
    public async Task<IReadOnlySet<string>> LoadAsync(string bookPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookPath);
        await _lock.WaitAsync(cancellationToken);
        try
        {
            await LoadCoreAsync(cancellationToken);
            return _cache!.GetValueOrDefault(Key(bookPath)) is { } keys
                ? keys.ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
        }
        finally
        {
            _lock.Release();
        }
    }

    public Task DismissAsync(string bookPath, string dismissalKey, CancellationToken cancellationToken = default) =>
        UpdateAsync(bookPath, dismissalKey, add: true, cancellationToken);

    public Task UndismissAsync(string bookPath, string dismissalKey, CancellationToken cancellationToken = default) =>
        UpdateAsync(bookPath, dismissalKey, add: false, cancellationToken);

    private async Task UpdateAsync(
        string bookPath,
        string dismissalKey,
        bool add,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(dismissalKey);

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await LoadCoreAsync(cancellationToken);
            var key = Key(bookPath);
            var keys = _cache!.GetValueOrDefault(key) ?? [];
            if (add)
            {
                if (!keys.Contains(dismissalKey, StringComparer.Ordinal))
                {
                    keys.Add(dismissalKey);
                }
            }
            else
            {
                keys.RemoveAll(candidate => string.Equals(candidate, dismissalKey, StringComparison.Ordinal));
            }

            _cache![key] = keys;
            await SaveCoreAsync(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return;
        }

        if (!File.Exists(_filePath))
        {
            _cache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            return;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            _cache = await JsonSerializer.DeserializeAsync<Dictionary<string, List<string>>>(
                stream,
                SerializerOptions,
                cancellationToken)
                ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            _cache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private async Task SaveCoreAsync(CancellationToken cancellationToken)
    {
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
                await JsonSerializer.SerializeAsync(stream, _cache, SerializerOptions, cancellationToken);
            }

            File.Move(temp, _filePath, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (IOException)
            {
                // The original dismissals file is still intact.
            }

            throw;
        }
    }

    private static string Key(string bookPath) => Path.GetFullPath(bookPath);
}
