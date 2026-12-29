using System.Collections.ObjectModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using TheBook.Agent;
using TheBook.Data;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

public enum AgentTranscriptKind
{
    User,
    Agent,
    Tool,
    Error,
}

/// <summary>One line in the Agent console transcript.</summary>
public sealed record AgentTranscriptEntry(AgentTranscriptKind Kind, string Header, string Text);

/// <summary>Values shown in the Agent settings panel; never contains a summary of the raw key.</summary>
public sealed record AgentSettingsEditorState(
    AgentProvider Provider,
    string Endpoint,
    string Model,
    string ApiKey,
    string EffectiveSummary);

/// <summary>
/// State and behavior for one Agent console dialog session. Local slash
/// commands run entirely offline against the read-only <see cref="BookToolHost"/>;
/// free text is sent to the configured OpenAI-compatible endpoint with the same
/// read-only tools. The conversation exists only for this dialog session and is
/// discarded on dispose or /clear. API keys are never written to the transcript
/// or status text.
/// </summary>
public partial class AgentConsoleViewModel : ObservableObject, IDisposable
{
    private const string WelcomeText =
        "Read-only accounting assistant. Type /help for offline commands, or ask a question about the open book. Alt+G still opens Go To navigation.";

    private const string HelpText =
        """
        Local commands (offline, no API key needed):
          /help      Show this help
          /settings  Toggle the agent settings panel
          /clear     Clear this conversation
          /summary   Book summary
          /accounts  Chart of accounts
          /tb        Trial balance
          /pl        Profit and loss
          /bs        Balance sheet
          /daybook   Daybook vouchers
          /recent    Recently opened books

        Anything else is sent to the configured agent with the read-only book tools.
        Configure provider (OpenAI, Claude, Google Gemini, OpenCode), endpoint, model, and API key with /settings or the gear button.
        Environment fallbacks: THEBOOK_AGENT_PROVIDER, THEBOOK_AGENT_ENDPOINT, THEBOOK_AGENT_MODEL, THEBOOK_AGENT_API_KEY.
        Alt+G opens Go To navigation; Ctrl+K opens this Agent console.
        """;

    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly AgentConsoleService _service;
    private readonly Func<string?> _bookPathProvider;
    private readonly Func<string> _bookNameProvider;
    private readonly Func<string?> _bookUsernameProvider;
    private readonly Func<string?> _bookPasswordProvider;
    private readonly List<AgentChatMessage> _conversation = [];
    private BookToolHost? _host;
    private string? _hostBookPath;
    private CancellationTokenSource? _requestCts;
    private bool _initialized;
    private bool _disposed;

    public AgentConsoleViewModel(
        AgentConsoleService service,
        Func<string?> bookPathProvider,
        Func<string> bookNameProvider,
        Func<string?>? bookUsernameProvider = null,
        Func<string?>? bookPasswordProvider = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(bookPathProvider);
        ArgumentNullException.ThrowIfNull(bookNameProvider);
        _service = service;
        _bookPathProvider = bookPathProvider;
        _bookNameProvider = bookNameProvider;
        _bookUsernameProvider = bookUsernameProvider ?? (() => null);
        _bookPasswordProvider = bookPasswordProvider ?? (() => null);
    }

    public ObservableCollection<AgentTranscriptEntry> Entries { get; } = [];

    [ObservableProperty]
    public partial string BookContext { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSettingsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>Seeds the welcome line and current book context once per dialog.</summary>
    public void Initialize()
    {
        if (_initialized || _disposed)
        {
            return;
        }

        _initialized = true;
        RefreshBookContext();
        AddEntry(
            AgentTranscriptKind.Agent,
            "The Book Agent",
            WelcomeText);
    }

    public void RefreshBookContext()
    {
        var path = _bookPathProvider();
        var name = _bookNameProvider();
        BookContext = string.IsNullOrWhiteSpace(path)
            ? "No book open — /help and /recent work offline; open a book to query its data."
            : $"Book: {(string.IsNullOrWhiteSpace(name) ? "Open book" : name)} · {path}";
    }

    public void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;

    public void CloseSettings() => IsSettingsOpen = false;

    public async Task<AgentSettingsEditorState> LoadSettingsForEditorAsync(
        CancellationToken cancellationToken = default)
    {
        var saved = await _service.LoadSettingsAsync(cancellationToken);
        var resolved = _service.SettingsStore.Resolve(saved);
        var savedKey = !string.IsNullOrWhiteSpace(saved.ApiKey);
        var environmentKey = !savedKey && !string.IsNullOrWhiteSpace(resolved.ApiKey);
        var keyStatus = savedKey
            ? "set (saved)"
            : environmentKey
                ? "set (environment)"
                : "not set";
        var providerName = AgentProviderCatalog.DisplayName(resolved.Provider);
        var summary = $"Effective: {providerName} · {resolved.Endpoint} · model {resolved.Model} · API key {keyStatus}";

        return new AgentSettingsEditorState(
            resolved.Provider,
            string.IsNullOrWhiteSpace(saved.Endpoint) ? resolved.Endpoint : saved.Endpoint.Trim(),
            string.IsNullOrWhiteSpace(saved.Model) ? resolved.Model : saved.Model.Trim(),
            saved.ApiKey ?? string.Empty,
            summary);
    }

    /// <summary>Persists editor values (blank becomes unset) and returns a safe status line.</summary>
    public async Task<string> SaveSettingsAsync(
        AgentProvider provider,
        string endpoint,
        string model,
        string apiKey,
        CancellationToken cancellationToken = default)
    {
        var settings = new AgentSettings(
            string.IsNullOrWhiteSpace(endpoint) ? null : endpoint.Trim(),
            string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim(),
            string.IsNullOrWhiteSpace(model) ? null : model.Trim(),
            provider);
        await _service.SaveSettingsAsync(settings, cancellationToken);
        return $"Saved {AgentProviderCatalog.DisplayName(provider)} settings to {_service.SettingsStore.FilePath}";
    }

    /// <summary>
    /// Handles one input line: local slash commands stay offline; any other
    /// text is a chat turn sent with the read-only tool host.
    /// </summary>
    public async Task SendAsync(string? text)
    {
        if (_disposed || IsBusy)
        {
            return;
        }

        var line = (text ?? string.Empty).Trim();
        if (line.Length == 0)
        {
            return;
        }

        RefreshBookContext();

        if (line.StartsWith('/'))
        {
            await ExecuteSlashCommandAsync(line);
            return;
        }

        await SendChatAsync(line);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _requestCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The request already completed and disposed its token source.
        }

        _host?.Dispose();
        _host = null;
        _hostBookPath = null;
        _conversation.Clear();
        Entries.Clear();
    }

    private async Task ExecuteSlashCommandAsync(string text)
    {
        var command = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
        switch (command)
        {
            case "/settings":
                ToggleSettings();
                return;
            case "/clear":
                ClearTranscript();
                return;
            case "/help":
                AddEntry(AgentTranscriptKind.User, "You", text);
                AddEntry(AgentTranscriptKind.Agent, "Local commands", HelpText);
                return;
        }

        var toolName = command switch
        {
            "/summary" => ToolCatalog.BookSummary,
            "/accounts" => ToolCatalog.ListAccounts,
            "/tb" => ToolCatalog.TrialBalance,
            "/pl" => ToolCatalog.ProfitAndLoss,
            "/bs" => ToolCatalog.BalanceSheet,
            "/daybook" => ToolCatalog.Daybook,
            "/recent" => ToolCatalog.ListRecentBooks,
            _ => null,
        };

        AddEntry(AgentTranscriptKind.User, "You", text);
        if (toolName is null)
        {
            AddEntry(
                AgentTranscriptKind.Error,
                "Unknown command",
                $"Unknown command {command}. Type /help to see the local commands: " +
                "/help, /settings, /clear, /summary, /accounts, /tb, /pl, /bs, /daybook, /recent.");
            return;
        }

        IsBusy = true;
        try
        {
            var host = GetOrCreateHost();
            var result = await host.ExecuteAsync(toolName, null, CancellationToken.None);
            AddToolResult(toolName, null, result.Text, result.IsError);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            AddEntry(AgentTranscriptKind.Error, "Tool error", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SendChatAsync(string text)
    {
        AddEntry(AgentTranscriptKind.User, "You", text);
        _conversation.Add(new AgentChatMessage("user", text));

        IsBusy = true;
        var cancellation = new CancellationTokenSource();
        _requestCts = cancellation;
        var cancellationToken = cancellation.Token;
        try
        {
            var resolved = await _service.ResolveSettingsAsync(cancellationToken);

            OpenAiAgentClient client;
            try
            {
                client = _service.CreateClient(resolved);
            }
            catch (AgentConfigurationException exception)
            {
                RollbackLastUserMessage(text);
                AddEntry(AgentTranscriptKind.Error, "Agent setup needed", exception.Message);
                return;
            }

            using (client)
            {
                var host = GetOrCreateHost();
                var result = await client.SendAsync(_conversation, host, cancellationToken);

                foreach (var call in result.ToolCalls)
                {
                    AddToolResult(call.ToolName, call.ArgumentsJson, call.ResultText, call.IsError);
                }

                var reply = string.IsNullOrWhiteSpace(result.Reply)
                    ? "(The agent returned no text.)"
                    : result.Reply.Trim();
                _conversation.Add(new AgentChatMessage("assistant", reply));
                AddEntry(AgentTranscriptKind.Agent, "Agent", reply);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RollbackLastUserMessage(text);
            AddEntry(AgentTranscriptKind.Error, "Cancelled", "The agent request was cancelled.");
        }
        catch (AgentConfigurationException exception)
        {
            RollbackLastUserMessage(text);
            AddEntry(AgentTranscriptKind.Error, "Agent setup needed", exception.Message);
        }
        catch (AgentRequestException exception)
        {
            RollbackLastUserMessage(text);
            AddEntry(AgentTranscriptKind.Error, "Agent request failed", exception.Message);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            RollbackLastUserMessage(text);
            AddEntry(AgentTranscriptKind.Error, "Agent error", exception.Message);
        }
        finally
        {
            if (ReferenceEquals(_requestCts, cancellation))
            {
                _requestCts = null;
            }

            cancellation.Dispose();
            IsBusy = false;
        }
    }

    private BookToolHost GetOrCreateHost()
    {
        var path = _bookPathProvider();
        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                normalized = Path.GetFullPath(path);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                normalized = path;
            }
        }

        if (_host is null || !string.Equals(_hostBookPath, normalized, StringComparison.OrdinalIgnoreCase))
        {
            _host?.Dispose();
            _host = new BookToolHost(
                normalized,
                bookUsername: _bookUsernameProvider(),
                bookPassword: _bookPasswordProvider());
            _hostBookPath = normalized;
        }

        return _host;
    }

    private void RollbackLastUserMessage(string text)
    {
        if (_conversation.Count > 0 &&
            _conversation[^1] is { Role: "user" } last &&
            string.Equals(last.Content, text, StringComparison.Ordinal))
        {
            _conversation.RemoveAt(_conversation.Count - 1);
        }
    }

    private void ClearTranscript()
    {
        _conversation.Clear();
        Entries.Clear();
        AddEntry(AgentTranscriptKind.Agent, "The Book Agent", WelcomeText);
    }

    private void AddEntry(AgentTranscriptKind kind, string header, string text)
    {
        if (_disposed)
        {
            return;
        }

        Entries.Add(new AgentTranscriptEntry(kind, header, text));
    }

    private void AddToolResult(string toolName, string? argumentsJson, string resultText, bool isError)
    {
        var header = $"Tool · {toolName}";
        if (isError)
        {
            AddEntry(
                AgentTranscriptKind.Error,
                $"{header} — error",
                FriendlyToolError(ExtractErrorMessage(resultText)));
            return;
        }

        var body = TryPrettyJson(resultText);
        if (!string.IsNullOrWhiteSpace(argumentsJson) &&
            argumentsJson.Trim() is not ("{}" or "null"))
        {
            body = $"args  {TryCompactJson(argumentsJson)}\n{body}";
        }

        AddEntry(AgentTranscriptKind.Tool, header, body);
    }

    private static string TryPrettyJson(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return JsonSerializer.Serialize(document.RootElement, PrettyJson);
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static string TryCompactJson(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return JsonSerializer.Serialize(document.RootElement, CompactJson);
        }
        catch (JsonException)
        {
            return text;
        }
    }

    /// <summary>
    /// The shared tool host message mentions the MCP server; in the in-app
    /// console, point at the book instead.
    /// </summary>
    private static string FriendlyToolError(string message) =>
        message.StartsWith("No book selected", StringComparison.Ordinal)
            ? "No book is open. Open a book in The Book to use this command; /recent lists recently opened books."
            : message;

    /// <summary>Pulls the error sentence out of a tool error result or isError wrapper.</summary>
    private static string ExtractErrorMessage(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("error", out var error) &&
                    error.ValueKind == JsonValueKind.String)
                {
                    return error.GetString() ?? text;
                }

                if (root.TryGetProperty("result", out var result) &&
                    result.ValueKind == JsonValueKind.Object &&
                    result.TryGetProperty("error", out var nested) &&
                    nested.ValueKind == JsonValueKind.String)
                {
                    return nested.GetString() ?? text;
                }
            }
        }
        catch (JsonException)
        {
            // Plain-text errors are shown as-is.
        }

        return text;
    }
}
