namespace TheBook.Data;

/// <summary>The AI providers supported by the in-app Agent console.</summary>
public enum AgentProvider
{
    OpenAI = 0,
    Claude = 1,
    Google = 2,
    OpenCode = 3,
}

/// <summary>Default connection details and environment fallback for one provider.</summary>
public sealed record AgentProviderPreset(
    AgentProvider Provider,
    string DisplayName,
    string DefaultEndpoint,
    string DefaultModel,
    string ApiKeyEnvironmentVariable);

/// <summary>
/// Provider presets. All four use the provider's OpenAI-compatible
/// /chat/completions endpoint so the same read-only tool loop works everywhere;
/// endpoints and model names stay editable in Agent settings.
/// </summary>
public static class AgentProviderCatalog
{
    public static IReadOnlyList<AgentProviderPreset> All { get; } =
    [
        new(
            AgentProvider.OpenAI,
            "OpenAI",
            "https://api.openai.com/v1",
            "gpt-4o-mini",
            "OPENAI_API_KEY"),
        new(
            AgentProvider.Claude,
            "Claude (Anthropic)",
            "https://api.anthropic.com/v1",
            "claude-sonnet-4-6",
            "ANTHROPIC_API_KEY"),
        new(
            AgentProvider.Google,
            "Google Gemini",
            "https://generativelanguage.googleapis.com/v1beta/openai",
            "gemini-3.5-flash",
            "GEMINI_API_KEY"),
        new(
            AgentProvider.OpenCode,
            "OpenCode",
            "https://opencode.ai/inference/openai/v1",
            "deepseek-v4.1-flash",
            "OPENCODE_API_KEY"),
    ];

    public static AgentProviderPreset Get(AgentProvider provider) =>
        All.FirstOrDefault(item => item.Provider == provider) ?? All[0];

    public static AgentProvider Parse(string? value, AgentProvider fallback = AgentProvider.OpenAI)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "openai" or "open-ai" or "gpt" => AgentProvider.OpenAI,
            "claude" or "anthropic" => AgentProvider.Claude,
            "google" or "gemini" => AgentProvider.Google,
            "opencode" or "open-code" => AgentProvider.OpenCode,
            _ => fallback,
        };
    }

    public static string DisplayName(AgentProvider provider) => Get(provider).DisplayName;
}
