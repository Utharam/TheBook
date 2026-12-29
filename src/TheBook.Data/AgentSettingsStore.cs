using System.Net;
using System.Text.Json;

namespace TheBook.Data;

/// <summary>
/// Per-user agent configuration: the OpenAI-compatible endpoint, optional API
/// key, and model. Stored in %LOCALAPPDATA%\TheBook\agent-settings.json, never
/// in a .ledger book. Null or blank fields mean "not set here"; the effective
/// value then falls back to the THEBOOK_AGENT_* environment variables and
/// finally the built-in defaults.
/// </summary>
public sealed record AgentSettings(
    string? Endpoint = null,
    string? ApiKey = null,
    string? Model = null,
    AgentProvider? Provider = null)
{
    public const string DefaultEndpoint = "https://api.openai.com/v1";
    public const string DefaultModel = "gpt-4o-mini";
    public const string EndpointEnvironmentVariable = "THEBOOK_AGENT_ENDPOINT";
    public const string ApiKeyEnvironmentVariable = "THEBOOK_AGENT_API_KEY";
    public const string ModelEnvironmentVariable = "THEBOOK_AGENT_MODEL";
    public const string ProviderEnvironmentVariable = "THEBOOK_AGENT_PROVIDER";

    /// <summary>Unset saved settings; effective values come from the resolver.</summary>
    public static AgentSettings Default { get; } = new();
}

/// <summary>
/// Effective agent configuration after saved settings, environment variables,
/// and defaults have been merged. Precedence is per field: a saved non-empty
/// value wins over the matching THEBOOK_AGENT_* environment variable, which
/// wins over the default (endpoint https://api.openai.com/v1, model
/// gpt-4o-mini, empty API key).
/// </summary>
public sealed record ResolvedAgentSettings(
    string Endpoint,
    string? ApiKey,
    string Model,
    AgentProvider Provider = AgentProvider.OpenAI)
{
    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);

    public bool IsLocalEndpoint => AgentSettingsStore.IsLocalEndpoint(Endpoint);
}

/// <summary>
/// Loads and saves <see cref="AgentSettings"/> atomically under a lock, like
/// <see cref="AppSettingsStore"/>. A missing, unreadable, or corrupt file falls
/// back to unset settings instead of blocking the Agent console, and unknown
/// JSON fields are ignored. Environment fallbacks are injected so tests never
/// depend on the process environment.
/// </summary>
public sealed class AgentSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filePath;
    private readonly Func<string, string?> _environment;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <param name="filePath">Path to the per-user JSON settings file.</param>
    /// <param name="environment">
    /// Environment lookup used for THEBOOK_AGENT_* fallbacks; defaults to
    /// <see cref="Environment.GetEnvironmentVariable(string)"/>.
    /// </param>
    public AgentSettingsStore(string filePath, Func<string, string?>? environment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
        _environment = environment ?? Environment.GetEnvironmentVariable;
    }

    public string FilePath => _filePath;

    /// <summary><c>%LOCALAPPDATA%\TheBook\agent-settings.json</c>.</summary>
    public static string DefaultFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TheBook",
        "agent-settings.json");

    /// <summary>
    /// True when the endpoint is an http(s) URL served from this machine:
    /// localhost, a *.localhost name, 127.0.0.0/8, or ::1. Such endpoints
    /// (Ollama, LM Studio, and similar local runners) may run without an API key.
    /// </summary>
    public static bool IsLocalEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return false;
        }

        if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        if (uri.IsLoopback)
        {
            return true;
        }

        var host = uri.Host.Trim('[', ']');
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    public async Task<AgentSettings> LoadAsync(CancellationToken cancellationToken = default)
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

    public async Task SaveAsync(AgentSettings settings, CancellationToken cancellationToken = default)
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

    /// <summary>Applies a change to the currently stored settings atomically.</summary>
    public async Task<AgentSettings> MutateAsync(
        Func<AgentSettings, AgentSettings> update,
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

    /// <summary>Loads saved settings and merges environment fallbacks and defaults.</summary>
    public async Task<ResolvedAgentSettings> ResolveAsync(CancellationToken cancellationToken = default)
    {
        var saved = await LoadAsync(cancellationToken);
        return Resolve(saved);
    }

    /// <summary>Merges saved settings with environment fallbacks and defaults.</summary>
    public ResolvedAgentSettings Resolve(AgentSettings saved)
    {
        ArgumentNullException.ThrowIfNull(saved);

        var provider = saved.Provider
            ?? AgentProviderCatalog.Parse(_environment(AgentSettings.ProviderEnvironmentVariable));
        var preset = AgentProviderCatalog.Get(provider);
        var endpoint = FirstNonEmpty(
            saved.Endpoint,
            _environment(AgentSettings.EndpointEnvironmentVariable),
            preset.DefaultEndpoint)!;
        var apiKey = FirstNonEmpty(
            saved.ApiKey,
            _environment(AgentSettings.ApiKeyEnvironmentVariable),
            _environment(preset.ApiKeyEnvironmentVariable));
        var model = FirstNonEmpty(
            saved.Model,
            _environment(AgentSettings.ModelEnvironmentVariable),
            preset.DefaultModel)!;

        return new ResolvedAgentSettings(endpoint, apiKey, model, provider);
    }

    private async Task<AgentSettings> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return AgentSettings.Default;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var settings = await JsonSerializer.DeserializeAsync<AgentSettings>(
                stream,
                SerializerOptions,
                cancellationToken);
            return settings ?? AgentSettings.Default;
        }
        catch (JsonException)
        {
            // Agent configuration is replaceable: a corrupt file falls back to
            // defaults instead of blocking the console. Unknown fields are
            // ignored by the serializer.
            return AgentSettings.Default;
        }
        catch (IOException)
        {
            return AgentSettings.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return AgentSettings.Default;
        }
    }

    private async Task SaveCoreAsync(AgentSettings settings, CancellationToken cancellationToken)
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

    private static string? FirstNonEmpty(string? first, string? second, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(first))
        {
            return first.Trim();
        }

        if (!string.IsNullOrWhiteSpace(second))
        {
            return second.Trim();
        }

        return fallback;
    }
}
