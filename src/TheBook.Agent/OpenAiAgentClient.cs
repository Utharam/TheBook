using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TheBook.Data;

namespace TheBook.Agent;

/// <summary>
/// Minimal OpenAI-compatible chat-completions client with function/tool
/// calling bound to the read-only <see cref="BookToolHost"/> catalog. It posts
/// to <c>{endpoint}/chat/completions</c>, executes requested tools, feeds the
/// results back as <c>role: "tool"</c> messages, and repeats for at most
/// <see cref="DefaultMaxToolRounds"/> tool rounds before stopping. All book
/// access remains read-only. API keys are sent only in the Authorization header
/// and are redacted from every error message.
/// </summary>
public sealed class OpenAiAgentClient : IDisposable
{
    public const int DefaultMaxToolRounds = 6;
    public const int ErrorBodySnippetLength = 500;

    /// <summary>System prompt sent first on every chat request.</summary>
    public const string SystemPrompt =
        "You are The Book's read-only accounting assistant. Use the provided tools to look up facts " +
        "from the user's book instead of guessing. You can only read: never post, edit, delete, or " +
        "create vouchers or accounts, and never claim that anything was posted or changed. " +
        "Amounts in tool output are integer minor units; format them using the book's currency and " +
        "decimalPlaces from the tool result and the user's locale. Answer concisely. " +
        "If no book is open, say so and mention that a book can be opened in The Book; " +
        "list_recent_books still works without an open book.";

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly ResolvedAgentSettings _settings;
    private readonly Uri _completionsUri;
    private readonly string _apiKey;
    private readonly int _maxToolRounds;
    private bool _disposed;

    /// <param name="settings">Effective agent configuration (already merged with env/defaults).</param>
    /// <param name="httpClient">
    /// Optional injected client (for example with a scripted handler in tests). Not disposed by
    /// this instance; when omitted the client creates and owns one.
    /// </param>
    /// <param name="maxToolRounds">Maximum tool-call rounds per user message; default 6.</param>
    /// <exception cref="AgentConfigurationException">
    /// The endpoint is not an http(s) URL, or a remote endpoint has no API key.
    /// </exception>
    public OpenAiAgentClient(
        ResolvedAgentSettings settings,
        HttpClient? httpClient = null,
        int maxToolRounds = DefaultMaxToolRounds)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (maxToolRounds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxToolRounds), "At least one tool round is required.");
        }

        var endpoint = settings.Endpoint?.Trim();
        if (string.IsNullOrWhiteSpace(endpoint) ||
            !Uri.TryCreate(endpoint, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            throw new AgentConfigurationException(
                $"The agent endpoint '{settings.Endpoint}' is not a valid http(s) URL. " +
                $"Open /settings in the Agent console to set an endpoint such as {AgentSettings.DefaultEndpoint}.");
        }

        var normalized = endpoint.TrimEnd('/');
        if (!normalized.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            normalized += "/chat/completions";
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var completionsUri))
        {
            throw new AgentConfigurationException(
                $"The agent endpoint '{settings.Endpoint}' is not a valid http(s) URL. " +
                "Open /settings in the Agent console to fix it.");
        }

        _completionsUri = completionsUri;
        _apiKey = settings.ApiKey?.Trim() ?? string.Empty;
        if (_apiKey.Length == 0 && !settings.IsLocalEndpoint)
        {
            throw new AgentConfigurationException(
                $"An API key is required for the remote agent endpoint {settings.Endpoint}. " +
                $"Open /settings in the Agent console and enter an API key, or set " +
                $"{AgentSettings.ApiKeyEnvironmentVariable}. A key is optional only for localhost, " +
                "127.0.0.1, or ::1 endpoints.",
                isMissingApiKey: true);
        }

        _settings = settings with
        {
            Endpoint = normalized,
            ApiKey = _apiKey.Length == 0 ? null : _apiKey,
            Model = string.IsNullOrWhiteSpace(settings.Model) ? AgentSettings.DefaultModel : settings.Model.Trim(),
        };
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _ownsHttpClient = httpClient is null;
        _maxToolRounds = maxToolRounds;
    }

    /// <summary>Normalized chat-completions URL used for requests.</summary>
    public string Endpoint => _completionsUri.ToString();

    /// <summary>
    /// Sends the conversation (system + history + tool round trips) until the
    /// model returns an answer without tool calls or the round limit is reached.
    /// Tool failures and malformed arguments are returned to the model as
    /// <c>isError: true</c> tool messages instead of throwing.
    /// </summary>
    public async Task<AgentChatResult> SendAsync(
        IReadOnlyList<AgentChatMessage> conversation,
        BookToolHost tools,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(tools);
        cancellationToken.ThrowIfCancellationRequested();

        var messages = new List<JsonObject>
        {
            new()
            {
                ["role"] = "system",
                ["content"] = SystemPrompt,
            },
        };
        foreach (var message in conversation)
        {
            var role = string.IsNullOrWhiteSpace(message.Role)
                ? "user"
                : message.Role.Trim().ToLowerInvariant();
            messages.Add(new JsonObject
            {
                ["role"] = role,
                ["content"] = message.Content ?? string.Empty,
            });
        }

        var toolCallsMade = new List<AgentToolCallRecord>();

        for (var round = 0; ; round++)
        {
            var (content, toolCalls) = await PostChatAsync(messages, tools.Tools, cancellationToken)
                .ConfigureAwait(false);

            if (toolCalls.Count == 0)
            {
                return new AgentChatResult(content ?? string.Empty, toolCallsMade);
            }

            if (round >= _maxToolRounds)
            {
                return new AgentChatResult(
                    $"Stopped after {_maxToolRounds} tool rounds without a final answer. Try a more specific question.",
                    toolCallsMade);
            }

            messages.Add(AssistantToolCallMessage(content, toolCalls));

            foreach (var call in toolCalls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var record = await ExecuteToolCallAsync(call, tools, cancellationToken).ConfigureAwait(false);
                toolCallsMade.Add(record);
                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = record.Id,
                    ["content"] = record.ResultText,
                });
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }

    private async Task<(string? Content, IReadOnlyList<AgentToolCall> ToolCalls)> PostChatAsync(
        IReadOnlyList<JsonObject> messages,
        IReadOnlyList<ToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        var body = BuildRequestBody(messages, tools);
        using var request = new HttpRequestMessage(HttpMethod.Post, _completionsUri)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (_apiKey.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            if (_settings.Provider == AgentProvider.Claude)
            {
                // Anthropic's OpenAI-compatible endpoint accepts the OpenAI
                // bearer token; sending its native key/version headers as well
                // keeps the request valid across compatibility-layer versions.
                request.Headers.TryAddWithoutValidation("x-api-key", _apiKey);
                request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentRequestException(
                $"The agent endpoint did not respond within {_http.Timeout.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException exception)
        {
            var authority = _completionsUri.GetLeftPart(UriPartial.Authority);
            throw new AgentRequestException(
                $"Could not reach the agent endpoint at {authority}: {Redact(exception.Message)}",
                innerException: exception);
        }

        using (response)
        {
            var responseBody = await response.Content
                .ReadAsStringAsync(cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var snippet = Snippet(responseBody, ErrorBodySnippetLength);
                var reason = string.IsNullOrWhiteSpace(response.ReasonPhrase)
                    ? string.Empty
                    : $" ({response.ReasonPhrase})";
                var suffix = snippet.Length == 0 ? "." : $": {snippet}";
                throw new AgentRequestException(
                    $"The agent endpoint returned HTTP {(int)response.StatusCode}{reason}{suffix}",
                    (int)response.StatusCode);
            }

            return ParseResponse(responseBody);
        }
    }

    private string BuildRequestBody(IReadOnlyList<JsonObject> messages, IReadOnlyList<ToolDefinition> tools)
    {
        var messagesArray = new JsonArray();
        foreach (var message in messages)
        {
            messagesArray.Add(message.DeepClone());
        }

        var toolsArray = new JsonArray();
        foreach (var tool in tools)
        {
            toolsArray.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["parameters"] = tool.InputSchema.DeepClone(),
                },
            });
        }

        var body = new JsonObject
        {
            ["model"] = _settings.Model,
            ["messages"] = messagesArray,
            ["tools"] = toolsArray,
            ["tool_choice"] = "auto",
        };
        return body.ToJsonString(AgentJson.Options);
    }

    private (string? Content, IReadOnlyList<AgentToolCall> ToolCalls) ParseResponse(string body)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new AgentRequestException(
                $"The agent endpoint returned invalid JSON: {Snippet(body, 200)}",
                innerException: exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new AgentRequestException(
                    "The agent endpoint returned an unexpected response (expected a JSON object).");
            }

            if (root.TryGetProperty("choices", out var choices) &&
                choices.ValueKind == JsonValueKind.Array &&
                choices.GetArrayLength() > 0 &&
                choices[0].ValueKind == JsonValueKind.Object &&
                choices[0].TryGetProperty("message", out var firstMessage) &&
                firstMessage.ValueKind == JsonValueKind.Object)
            {
                var content = ReadContent(firstMessage);
                var toolCalls = ReadToolCalls(firstMessage);
                return (content, toolCalls);
            }

            if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
            {
                var errorText = error.ValueKind == JsonValueKind.Object
                    ? GetString(error, "message") ?? error.GetRawText()
                    : error.ToString();
                throw new AgentRequestException(
                    $"The agent endpoint returned an error: {Snippet(errorText, 300)}");
            }

            throw new AgentRequestException(
                "The agent endpoint returned no choices. Check that the endpoint is an OpenAI-compatible " +
                "/chat/completions API and that the model name is valid.");
        }
    }

    private static string? ReadContent(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content))
        {
            return null;
        }

        switch (content.ValueKind)
        {
            case JsonValueKind.String:
                return content.GetString();
            case JsonValueKind.Array:
                var parts = new List<string>();
                foreach (var part in content.EnumerateArray())
                {
                    if (part.ValueKind == JsonValueKind.String)
                    {
                        parts.Add(part.GetString() ?? string.Empty);
                    }
                    else if (part.ValueKind == JsonValueKind.Object &&
                             part.TryGetProperty("text", out var text))
                    {
                        if (text.ValueKind == JsonValueKind.String)
                        {
                            parts.Add(text.GetString() ?? string.Empty);
                        }
                        else if (text.ValueKind == JsonValueKind.Object &&
                                 text.TryGetProperty("value", out var value) &&
                                 value.ValueKind == JsonValueKind.String)
                        {
                            parts.Add(value.GetString() ?? string.Empty);
                        }
                    }
                }

                var joined = string.Join("\n", parts.Where(part => part.Length > 0));
                return joined.Length == 0 ? null : joined;
            default:
                return null;
        }
    }

    private static IReadOnlyList<AgentToolCall> ReadToolCalls(JsonElement message)
    {
        if (!message.TryGetProperty("tool_calls", out var toolCalls) ||
            toolCalls.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var calls = new List<AgentToolCall>();
        var index = 0;
        foreach (var item in toolCalls.EnumerateArray())
        {
            index++;
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var id = GetString(item, "id");
            if (string.IsNullOrWhiteSpace(id))
            {
                id = $"call_{index}";
            }

            var name = string.Empty;
            var arguments = string.Empty;
            if (item.TryGetProperty("function", out var function) &&
                function.ValueKind == JsonValueKind.Object)
            {
                name = GetString(function, "name") ?? string.Empty;
                if (function.TryGetProperty("arguments", out var args))
                {
                    arguments = args.ValueKind switch
                    {
                        JsonValueKind.String => args.GetString() ?? string.Empty,
                        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                        _ => args.GetRawText(),
                    };
                }
            }

            calls.Add(new AgentToolCall(id, name, arguments));
        }

        return calls;
    }

    private static async Task<AgentToolCallRecord> ExecuteToolCallAsync(
        AgentToolCall call,
        BookToolHost tools,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(call.Name))
        {
            return ToolError(call, "The model requested a tool without a function name.");
        }

        JsonElement? arguments = null;
        if (!string.IsNullOrWhiteSpace(call.ArgumentsJson))
        {
            try
            {
                using var document = JsonDocument.Parse(call.ArgumentsJson);
                arguments = document.RootElement.Clone();
            }
            catch (JsonException exception)
            {
                // Malformed arguments are the model's mistake, not a crash:
                // report the error back as a tool message so it can recover.
                return ToolError(
                    call,
                    $"Invalid JSON arguments for tool '{call.Name}': {exception.Message}");
            }
        }

        var result = await tools.ExecuteAsync(call.Name, arguments, cancellationToken).ConfigureAwait(false);
        var content = result.IsError ? MarkError(result.Text) : result.Text;
        return new AgentToolCallRecord(call.Id, call.Name, call.ArgumentsJson, content, result.IsError);
    }

    private static AgentToolCallRecord ToolError(AgentToolCall call, string message) =>
        new(
            call.Id,
            call.Name,
            call.ArgumentsJson,
            AgentJson.Serialize(new { isError = true, error = message }),
            true);

    private static string MarkError(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return AgentJson.Serialize(new { isError = true, result = document.RootElement.Clone() });
        }
        catch (JsonException)
        {
            return AgentJson.Serialize(new { isError = true, error = text });
        }
    }

    private static JsonObject AssistantToolCallMessage(string? content, IReadOnlyList<AgentToolCall> toolCalls)
    {
        var calls = new JsonArray();
        foreach (var call in toolCalls)
        {
            calls.Add(new JsonObject
            {
                ["id"] = call.Id,
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = call.Name,
                    ["arguments"] = call.ArgumentsJson,
                },
            });
        }

        return new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = content is null ? null : JsonValue.Create(content),
            ["tool_calls"] = calls,
        };
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private string Redact(string text)
    {
        if (string.IsNullOrEmpty(text) || _apiKey.Length == 0)
        {
            return text;
        }

        return text.Replace(_apiKey, "[redacted]", StringComparison.Ordinal);
    }

    private string Snippet(string body, int maxLength)
    {
        var redacted = Redact(body ?? string.Empty);
        var collapsed = string.Join(
            ' ',
            redacted.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= maxLength
            ? collapsed
            : collapsed[..maxLength] + "…";
    }
}
