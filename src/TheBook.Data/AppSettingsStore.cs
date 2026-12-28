using System.Text.Json;

namespace TheBook.Data;

/// <summary>
/// User-level app state: the chosen theme, the recent-books list, and the
/// interaction layout (null or unknown means the default Utharam layout).
/// It is stored as one JSON file in %LOCALAPPDATA%\TheBook\settings.json —
/// UI state never reaches the .ledger file.
/// </summary>
public sealed record AppSettings(
    string? Theme,
    IReadOnlyList<RecentBook> RecentBooks,
    string? Layout = null);

/// <summary>
/// Loads and saves <see cref="AppSettings"/>. Every write is a read-modify-write
/// under a lock so the theme and the recent books never clobber each other.
/// </summary>
public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AppSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await SaveCoreAsync(settings, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Applies a change to the current settings atomically.</summary>
    public async Task<AppSettings> MutateAsync(
        Func<AppSettings, AppSettings> update,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var current = await LoadCoreAsync(cancellationToken);
            var updated = update(current);
            await SaveCoreAsync(updated, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<AppSettings> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new AppSettings(null, []);
        }

        await using var stream = File.OpenRead(_filePath);
        try
        {
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(
                stream,
                SerializerOptions,
                cancellationToken);
            return settings is null
                ? new AppSettings(null, [])
                : settings with { RecentBooks = settings.RecentBooks ?? [] };
        }
        catch (JsonException)
        {
            // App state is replaceable: a corrupt settings file falls back to
            // defaults instead of blocking startup or book operations.
            return new AppSettings(null, []);
        }
    }

    private async Task SaveCoreAsync(AppSettings settings, CancellationToken cancellationToken)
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
                await JsonSerializer.SerializeAsync(stream, settings, SerializerOptions, cancellationToken);
            }

            File.Move(temp, _filePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch (IOException)
            {
                // The original settings file is still intact.
            }

            throw;
        }
    }
}
