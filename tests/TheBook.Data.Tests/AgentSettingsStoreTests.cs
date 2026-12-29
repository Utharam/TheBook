using TheBook.Data;

namespace TheBook.Data.Tests;

public class AgentSettingsStoreTests : BookTest
{
    private string SettingsPath() => Path.Combine(TempDirectory(), "agent-settings.json");

    private static Func<string, string?> Env(params (string Key, string? Value)[] pairs) =>
        key => pairs.FirstOrDefault(pair => pair.Key == key).Value;

    [Fact]
    public void Default_path_targets_local_app_data()
    {
        Assert.EndsWith(
            Path.Combine("TheBook", "agent-settings.json"),
            AgentSettingsStore.DefaultFilePath,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Missing_file_returns_unset_settings_and_resolves_to_defaults()
    {
        var store = new AgentSettingsStore(SettingsPath(), Env());

        var saved = await store.LoadAsync();
        Assert.Null(saved.Endpoint);
        Assert.Null(saved.ApiKey);
        Assert.Null(saved.Model);

        var resolved = await store.ResolveAsync();
        Assert.Equal("https://api.openai.com/v1", resolved.Endpoint);
        Assert.Equal("gpt-4o-mini", resolved.Model);
        Assert.Null(resolved.ApiKey);
        Assert.False(resolved.HasApiKey);
        Assert.False(resolved.IsLocalEndpoint);
    }

    [Theory]
    [InlineData(AgentProvider.OpenAI, "https://api.openai.com/v1", "gpt-4o-mini", "OPENAI_API_KEY")]
    [InlineData(AgentProvider.Claude, "https://api.anthropic.com/v1", "claude-sonnet-4-6", "ANTHROPIC_API_KEY")]
    [InlineData(AgentProvider.Google, "https://generativelanguage.googleapis.com/v1beta/openai", "gemini-3.5-flash", "GEMINI_API_KEY")]
    [InlineData(AgentProvider.OpenCode, "https://opencode.ai/inference/openai/v1", "deepseek-v4.1-flash", "OPENCODE_API_KEY")]
    public async Task Provider_presets_supply_endpoint_model_and_provider_key_fallback(
        AgentProvider provider,
        string expectedEndpoint,
        string expectedModel,
        string providerKeyVariable)
    {
        var preset = AgentProviderCatalog.Get(provider);
        Assert.Equal(expectedEndpoint, preset.DefaultEndpoint);
        Assert.Equal(expectedModel, preset.DefaultModel);
        Assert.Equal(providerKeyVariable, preset.ApiKeyEnvironmentVariable);

        var store = new AgentSettingsStore(
            SettingsPath(),
            Env((providerKeyVariable, "provider-key")));
        await store.SaveAsync(new AgentSettings(Provider: provider));

        var resolved = await store.ResolveAsync();
        Assert.Equal(provider, resolved.Provider);
        Assert.Equal(expectedEndpoint, resolved.Endpoint);
        Assert.Equal(expectedModel, resolved.Model);
        Assert.Equal("provider-key", resolved.ApiKey);
    }

    [Fact]
    public async Task Provider_environment_variable_resolves_provider_and_preset()
    {
        var store = new AgentSettingsStore(
            SettingsPath(),
            Env(
                ("THEBOOK_AGENT_PROVIDER", "gemini"),
                ("GEMINI_API_KEY", "gem-key")));

        var resolved = await store.ResolveAsync();

        Assert.Equal(AgentProvider.Google, resolved.Provider);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai", resolved.Endpoint);
        Assert.Equal("gemini-3.5-flash", resolved.Model);
        Assert.Equal("gem-key", resolved.ApiKey);
    }

    [Fact]
    public async Task Provider_round_trips_and_saved_fields_win_over_preset_defaults()
    {
        var path = SettingsPath();
        var store = new AgentSettingsStore(path, Env());
        await store.SaveAsync(new AgentSettings(
            "https://custom.example/v1",
            "custom-key",
            "custom-model",
            AgentProvider.OpenCode));

        var loaded = await new AgentSettingsStore(path, Env()).LoadAsync();
        Assert.Equal(AgentProvider.OpenCode, loaded.Provider);
        var resolved = new AgentSettingsStore(path, Env()).Resolve(loaded);
        Assert.Equal(AgentProvider.OpenCode, resolved.Provider);
        Assert.Equal("https://custom.example/v1", resolved.Endpoint);
        Assert.Equal("custom-model", resolved.Model);
        Assert.Equal("custom-key", resolved.ApiKey);
    }

    [Fact]
    public async Task Settings_round_trip_through_one_json_file()
    {
        var path = SettingsPath();
        var store = new AgentSettingsStore(path, Env());

        await store.SaveAsync(new AgentSettings(
            "http://localhost:11434/v1/",
            "sk-local-key",
            "llama3.2"));

        var loaded = await new AgentSettingsStore(path, Env()).LoadAsync();
        Assert.Equal("http://localhost:11434/v1/", loaded.Endpoint);
        Assert.Equal("sk-local-key", loaded.ApiKey);
        Assert.Equal("llama3.2", loaded.Model);

        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"endpoint\"", json, StringComparison.Ordinal);
        Assert.Contains("\"apiKey\"", json, StringComparison.Ordinal);
        Assert.Contains("\"model\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mutate_preserves_other_fields()
    {
        var store = new AgentSettingsStore(SettingsPath(), Env());
        await store.SaveAsync(new AgentSettings("https://saved.example/v1", "saved-key", "saved-model"));

        await store.MutateAsync(current => current with { Model = "next-model" });

        var loaded = await store.LoadAsync();
        Assert.Equal("https://saved.example/v1", loaded.Endpoint);
        Assert.Equal("saved-key", loaded.ApiKey);
        Assert.Equal("next-model", loaded.Model);
    }

    [Fact]
    public async Task Corrupt_file_falls_back_to_defaults()
    {
        var path = SettingsPath();
        await File.WriteAllTextAsync(path, "{ not json ");

        var store = new AgentSettingsStore(path, Env());
        var loaded = await store.LoadAsync();

        Assert.Null(loaded.Endpoint);
        Assert.Null(loaded.ApiKey);
        Assert.Null(loaded.Model);
        var resolved = store.Resolve(loaded);
        Assert.Equal(AgentSettings.DefaultEndpoint, resolved.Endpoint);
        Assert.Equal(AgentSettings.DefaultModel, resolved.Model);
        Assert.Null(resolved.ApiKey);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    public async Task Non_object_json_falls_back_to_defaults(string json)
    {
        var path = SettingsPath();
        await File.WriteAllTextAsync(path, json);

        var loaded = await new AgentSettingsStore(path, Env()).LoadAsync();

        Assert.Null(loaded.Endpoint);
        Assert.Null(loaded.ApiKey);
        Assert.Null(loaded.Model);
    }

    [Fact]
    public async Task Unknown_fields_are_tolerated()
    {
        var path = SettingsPath();
        await File.WriteAllTextAsync(
            path,
            """
            {
              "endpoint": "http://localhost:11434/v1",
              "model": "local-model",
              "apiKey": "local-key",
              "unknownField": { "nested": true },
              "another": [1, 2, 3]
            }
            """);

        var loaded = await new AgentSettingsStore(path, Env()).LoadAsync();

        Assert.Equal("http://localhost:11434/v1", loaded.Endpoint);
        Assert.Equal("local-model", loaded.Model);
        Assert.Equal("local-key", loaded.ApiKey);
    }

    [Fact]
    public async Task Environment_variables_fall_back_when_saved_values_are_missing_or_blank()
    {
        var path = SettingsPath();
        var env = Env(
            ("THEBOOK_AGENT_ENDPOINT", "http://localhost:11434/v1"),
            ("THEBOOK_AGENT_API_KEY", "env-key"),
            ("THEBOOK_AGENT_MODEL", "env-model"));
        var store = new AgentSettingsStore(path, env);
        await store.SaveAsync(new AgentSettings("", "   ", null));

        var resolved = await store.ResolveAsync();

        Assert.Equal("http://localhost:11434/v1", resolved.Endpoint);
        Assert.Equal("env-key", resolved.ApiKey);
        Assert.Equal("env-model", resolved.Model);
        Assert.True(resolved.HasApiKey);
        Assert.True(resolved.IsLocalEndpoint);
    }

    [Fact]
    public async Task Non_empty_saved_values_win_over_environment_variables()
    {
        var store = new AgentSettingsStore(
            SettingsPath(),
            Env(
                ("THEBOOK_AGENT_ENDPOINT", "https://env.example/v1"),
                ("THEBOOK_AGENT_API_KEY", "env-key"),
                ("THEBOOK_AGENT_MODEL", "env-model")));
        await store.SaveAsync(new AgentSettings("https://saved.example/v1", "saved-key", "saved-model"));

        var resolved = await store.ResolveAsync();

        Assert.Equal("https://saved.example/v1", resolved.Endpoint);
        Assert.Equal("saved-key", resolved.ApiKey);
        Assert.Equal("saved-model", resolved.Model);
        Assert.False(resolved.IsLocalEndpoint);
    }

    [Fact]
    public async Task Precedence_is_resolved_per_field()
    {
        var store = new AgentSettingsStore(
            SettingsPath(),
            Env(
                ("THEBOOK_AGENT_ENDPOINT", "https://env.example/v1"),
                ("THEBOOK_AGENT_API_KEY", "env-key"),
                ("THEBOOK_AGENT_MODEL", "env-model")));
        await store.SaveAsync(new AgentSettings("https://saved.example/v1", null, ""));

        var resolved = await store.ResolveAsync();

        Assert.Equal("https://saved.example/v1", resolved.Endpoint);
        Assert.Equal("env-key", resolved.ApiKey);
        Assert.Equal("env-model", resolved.Model);
    }

    [Fact]
    public async Task Blank_environment_values_fall_back_to_defaults()
    {
        var store = new AgentSettingsStore(
            SettingsPath(),
            Env(
                ("THEBOOK_AGENT_ENDPOINT", "   "),
                ("THEBOOK_AGENT_API_KEY", ""),
                ("THEBOOK_AGENT_MODEL", null)));

        var resolved = await store.ResolveAsync();

        Assert.Equal(AgentSettings.DefaultEndpoint, resolved.Endpoint);
        Assert.Equal(AgentSettings.DefaultModel, resolved.Model);
        Assert.Null(resolved.ApiKey);
    }

    [Theory]
    [InlineData("http://localhost:11434/v1", true)]
    [InlineData("https://LOCALHOST:1234/v1", true)]
    [InlineData("http://127.0.0.1:1234/v1", true)]
    [InlineData("http://127.0.0.2:1234", true)]
    [InlineData("http://[::1]:11434/v1", true)]
    [InlineData("http://api.localhost/v1", true)]
    [InlineData("https://api.openai.com/v1", false)]
    [InlineData("https://localhost.example.com/v1", false)]
    [InlineData("https://10.0.0.5/v1", false)]
    [InlineData("ftp://localhost/v1", false)]
    [InlineData("localhost:11434", false)]
    [InlineData("not a url", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Local_endpoint_detection(string? endpoint, bool expected)
    {
        Assert.Equal(expected, AgentSettingsStore.IsLocalEndpoint(endpoint));
    }

    [Fact]
    public async Task Concurrent_saves_leave_valid_json_and_no_temp_files()
    {
        var directory = TempDirectory();
        var path = Path.Combine(directory, "agent-settings.json");
        var store = new AgentSettingsStore(path, Env());

        await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            store.SaveAsync(new AgentSettings($"http://localhost:{11434 + index}/v1", null, $"m{index}"))));

        var loaded = await store.LoadAsync();
        Assert.StartsWith("http://localhost:", loaded.Endpoint, StringComparison.Ordinal);
        Assert.EndsWith("/v1", loaded.Endpoint, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp-*"));
    }
}
