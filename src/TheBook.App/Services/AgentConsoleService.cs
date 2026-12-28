using TheBook.Agent;
using TheBook.Data;

namespace TheBook_App.Services;

/// <summary>
/// Shared wiring for the in-app Agent console: resolves saved/environment agent
/// settings and creates OpenAI-compatible chat clients over one pooled
/// <see cref="HttpClient"/>. Each dialog session keeps its own conversation,
/// settings editor, and read-only <see cref="BookToolHost"/>.
/// </summary>
public sealed class AgentConsoleService
{
    private readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(120),
    };

    public AgentConsoleService(AgentSettingsStore settingsStore)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        SettingsStore = settingsStore;
    }

    public AgentSettingsStore SettingsStore { get; }

    public Task<AgentSettings> LoadSettingsAsync(CancellationToken cancellationToken = default) =>
        SettingsStore.LoadAsync(cancellationToken);

    public Task<ResolvedAgentSettings> ResolveSettingsAsync(CancellationToken cancellationToken = default) =>
        SettingsStore.ResolveAsync(cancellationToken);

    public Task SaveSettingsAsync(AgentSettings settings, CancellationToken cancellationToken = default) =>
        SettingsStore.SaveAsync(settings, cancellationToken);

    /// <summary>
    /// Creates a chat client for the resolved settings. Throws
    /// <see cref="AgentConfigurationException"/> when the endpoint is invalid or
    /// a remote endpoint has no key. The client borrows the pooled HttpClient.
    /// </summary>
    public OpenAiAgentClient CreateClient(ResolvedAgentSettings settings) =>
        new(settings, _httpClient);
}
