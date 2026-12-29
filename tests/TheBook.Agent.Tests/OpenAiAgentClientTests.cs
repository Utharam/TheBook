using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TheBook.Data;

namespace TheBook.Agent.Tests;

public sealed class OpenAiAgentClientTests : ToolTestBase
{
    private const string TestKey = "sk-test-secret-12345";

    private static ResolvedAgentSettings RemoteSettings(string? apiKey = TestKey) =>
        new("https://api.openai.com/v1", apiKey, "gpt-4o-mini");

    private static HttpResponseMessage JsonResponse(
        string body,
        HttpStatusCode status = HttpStatusCode.OK,
        string mediaType = "application/json") =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType),
        };

    private static JsonElement Body(CapturedRequest request)
    {
        using var document = JsonDocument.Parse(request.Body!);
        return document.RootElement.Clone();
    }

    private static List<JsonElement> Messages(JsonElement requestBody) =>
        requestBody.GetProperty("messages").EnumerateArray().Select(message => message.Clone()).ToList();

    [Fact]
    public async Task Plain_answer_posts_expected_request_and_maps_tool_catalog_schema()
    {
        var handler = ScriptedHandler.Json(
            """
            {"choices":[{"message":{"role":"assistant","content":"Your cash balance is INR 630.00."}}]}
            """);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync(
            [new AgentChatMessage("user", "What is my cash balance?")],
            host);

        Assert.Equal("Your cash balance is INR 630.00.", result.Reply);
        Assert.Empty(result.ToolCalls);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.openai.com/v1/chat/completions", request.Uri!.ToString());
        Assert.Equal($"Bearer {TestKey}", request.Authorization);
        Assert.Equal("application/json", request.ContentType);

        var body = Body(request);
        Assert.Equal("gpt-4o-mini", body.GetProperty("model").GetString());
        Assert.Equal("auto", body.GetProperty("tool_choice").GetString());

        var messages = Messages(body);
        Assert.Equal(2, messages.Count);
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        var systemPrompt = messages[0].GetProperty("content").GetString()!;
        Assert.Contains("read-only", systemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("never post", systemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("minor units", systemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("What is my cash balance?", messages[1].GetProperty("content").GetString());

        var tools = body.GetProperty("tools");
        Assert.Equal(ToolCatalog.Tools.Count, tools.GetArrayLength());
        for (var index = 0; index < ToolCatalog.Tools.Count; index++)
        {
            var expected = ToolCatalog.Tools[index];
            var actual = tools[index];
            Assert.Equal("function", actual.GetProperty("type").GetString());
            var function = actual.GetProperty("function");
            Assert.Equal(expected.Name, function.GetProperty("name").GetString());
            Assert.Equal(expected.Description, function.GetProperty("description").GetString());
            var expectedSchema = JsonNode.Parse(expected.InputSchema.ToJsonString());
            var actualSchema = JsonNode.Parse(function.GetProperty("parameters").GetRawText());
            Assert.True(JsonNode.DeepEquals(expectedSchema, actualSchema));
        }
    }

    [Fact]
    public async Task Claude_provider_posts_chat_completions_with_bearer_and_native_headers()
    {
        var handler = ScriptedHandler.Json(
            """{"choices":[{"message":{"content":"Claude reply"}}]}""");
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(
            new ResolvedAgentSettings(
                "https://api.anthropic.com/v1",
                TestKey,
                "claude-sonnet-4-6",
                AgentProvider.Claude),
            http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "hi")], host);

        Assert.Equal("Claude reply", result.Reply);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.anthropic.com/v1/chat/completions", request.Uri!.ToString());
        Assert.Equal($"Bearer {TestKey}", request.Authorization);
        Assert.Equal(TestKey, request.XApiKey);
        Assert.Equal("2023-06-01", request.AnthropicVersion);
        var body = Body(request);
        Assert.Equal("claude-sonnet-4-6", body.GetProperty("model").GetString());
    }

    [Theory]
    [InlineData("https://api.openai.com/v1/", "https://api.openai.com/v1/chat/completions")]
    [InlineData("https://api.openai.com/v1", "https://api.openai.com/v1/chat/completions")]
    [InlineData("https://api.openai.com/v1/chat/completions", "https://api.openai.com/v1/chat/completions")]
    [InlineData("http://localhost:11434/v1///", "http://localhost:11434/v1/chat/completions")]
    public async Task Endpoint_is_normalized_to_a_single_chat_completions_path(string endpoint, string expected)
    {
        var handler = ScriptedHandler.Json(
            """{"choices":[{"message":{"content":"ok"}}]}""");
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(
            new ResolvedAgentSettings(endpoint, endpoint.Contains("localhost", StringComparison.Ordinal) ? null : TestKey, "m"),
            http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "hi")], host);

        Assert.Equal("ok", result.Reply);
        Assert.Equal(expected, Assert.Single(handler.Requests).Uri!.ToString());
    }

    [Theory]
    [InlineData("http://localhost:11434/v1")]
    [InlineData("http://127.0.0.1:1234/v1")]
    [InlineData("http://[::1]:11434/v1")]
    public void Local_endpoints_do_not_require_an_api_key(string endpoint)
    {
        using var client = new OpenAiAgentClient(
            new ResolvedAgentSettings(endpoint, null, "local-model"));

        Assert.Equal(endpoint.TrimEnd('/') + "/chat/completions", client.Endpoint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Remote_endpoint_without_key_throws_actionable_configuration_error(string? key)
    {
        var exception = Assert.Throws<AgentConfigurationException>(() =>
            new OpenAiAgentClient(new ResolvedAgentSettings("https://api.openai.com/v1", key, "gpt-4o-mini")));

        Assert.True(exception.IsMissingApiKey);
        Assert.Contains("API key", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/settings", exception.Message, StringComparison.Ordinal);
        Assert.Contains("THEBOOK_AGENT_API_KEY", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com/v1")]
    public void Invalid_endpoint_throws_configuration_error_without_leaking_the_key(string endpoint)
    {
        var exception = Assert.Throws<AgentConfigurationException>(() =>
            new OpenAiAgentClient(new ResolvedAgentSettings(endpoint, TestKey, "gpt-4o-mini")));

        Assert.False(exception.IsMissingApiKey);
        Assert.Contains("endpoint", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Local_endpoint_without_key_omits_the_authorization_header()
    {
        var handler = ScriptedHandler.Json(
            """{"choices":[{"message":{"content":"local ok"}}]}""");
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(
            new ResolvedAgentSettings("http://localhost:11434/v1", null, "llama3"),
            http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "hi")], host);

        Assert.Equal("local ok", result.Reply);
        var request = Assert.Single(handler.Requests);
        Assert.Null(request.Authorization);
        Assert.Equal("http://localhost:11434/v1/chat/completions", request.Uri!.ToString());
    }

    [Fact]
    public async Task Tool_call_is_executed_and_result_is_sent_back_before_final_answer()
    {
        var bookPath = TempBook();
        await CreateSeededBookAsync(bookPath);
        var handler = ScriptedHandler.Json(
            """
            {"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"call_tb","type":"function","function":{"name":"trial_balance","arguments":"{}"}}]}}]}
            """,
            """
            {"choices":[{"message":{"role":"assistant","content":"Assets and equity are INR 630.00."}}]}
            """);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            bookPath,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "Run a trial balance")], host);

        Assert.Equal("Assets and equity are INR 630.00.", result.Reply);
        var tool = Assert.Single(result.ToolCalls);
        Assert.Equal("trial_balance", tool.ToolName);
        Assert.Equal("call_tb", tool.Id);
        Assert.False(tool.IsError);
        Assert.Contains("\"currency\":\"INR\"", tool.ResultText, StringComparison.Ordinal);
        Assert.Equal(2, handler.Requests.Count);

        var firstMessages = Messages(Body(handler.Requests[0]));
        Assert.Equal(2, firstMessages.Count);

        var secondMessages = Messages(Body(handler.Requests[1]));
        Assert.Equal(4, secondMessages.Count);
        Assert.Equal("assistant", secondMessages[2].GetProperty("role").GetString());
        var announced = secondMessages[2].GetProperty("tool_calls")[0];
        Assert.Equal("call_tb", announced.GetProperty("id").GetString());
        Assert.Equal("trial_balance", announced.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("{}", announced.GetProperty("function").GetProperty("arguments").GetString());

        var toolMessage = secondMessages[3];
        Assert.Equal("tool", toolMessage.GetProperty("role").GetString());
        Assert.Equal("call_tb", toolMessage.GetProperty("tool_call_id").GetString());
        var content = toolMessage.GetProperty("content").GetString()!;
        Assert.Contains("\"currency\":\"INR\"", content, StringComparison.Ordinal);
        Assert.Contains("\"rows\"", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Multiple_tool_calls_in_one_response_are_all_executed_and_returned()
    {
        var bookPath = TempBook();
        await CreateSeededBookAsync(bookPath);
        var handler = ScriptedHandler.Json(
            """
            {"choices":[{"message":{"role":"assistant","content":"","tool_calls":[
              {"id":"call_a","type":"function","function":{"name":"book_summary","arguments":"{}"}},
              {"id":"call_b","type":"function","function":{"name":"list_accounts","arguments":"{\"type\":\"Asset\"}"}}
            ]}}]}
            """,
            """
            {"choices":[{"message":{"role":"assistant","content":"Summary and asset accounts ready."}}]}
            """);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            bookPath,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "Summarize and list assets")], host);

        Assert.Equal("Summary and asset accounts ready.", result.Reply);
        Assert.Equal(
            ["book_summary", "list_accounts"],
            result.ToolCalls.Select(call => call.ToolName));
        Assert.All(result.ToolCalls, call => Assert.False(call.IsError));

        var secondMessages = Messages(Body(handler.Requests[1]));
        var toolMessages = secondMessages
            .Where(message => message.GetProperty("role").GetString() == "tool")
            .ToList();
        Assert.Equal(2, toolMessages.Count);
        Assert.Equal("call_a", toolMessages[0].GetProperty("tool_call_id").GetString());
        var summary = toolMessages[0].GetProperty("content").GetString()!;
        Assert.Contains("\"name\":\"Test Books\"", summary, StringComparison.Ordinal);
        Assert.Equal("call_b", toolMessages[1].GetProperty("tool_call_id").GetString());
        var accounts = toolMessages[1].GetProperty("content").GetString()!;
        Assert.Contains("\"type\":\"Asset\"", accounts, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"Cash\"", accounts, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_tool_arguments_are_fed_back_as_tool_error_instead_of_crashing()
    {
        var handler = ScriptedHandler.Json(
            """
            {"choices":[{"message":{"role":"assistant","tool_calls":[{"id":"bad1","type":"function","function":{"name":"trial_balance","arguments":"{not-json"}}]}}]}
            """,
            """
            {"choices":[{"message":{"role":"assistant","content":"I could not read the tool arguments, please try again."}}]}
            """);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "Trial balance")], host);

        Assert.Equal("I could not read the tool arguments, please try again.", result.Reply);
        Assert.Equal(2, handler.Requests.Count);
        var tool = Assert.Single(result.ToolCalls);
        Assert.True(tool.IsError);
        Assert.Contains("\"isError\":true", tool.ResultText, StringComparison.Ordinal);
        Assert.Contains("Invalid JSON arguments", tool.ResultText, StringComparison.Ordinal);

        var secondMessages = Messages(Body(handler.Requests[1]));
        var toolMessage = secondMessages[^1];
        Assert.Equal("tool", toolMessage.GetProperty("role").GetString());
        Assert.Equal("bad1", toolMessage.GetProperty("tool_call_id").GetString());
        var content = toolMessage.GetProperty("content").GetString()!;
        Assert.Contains("\"isError\":true", content, StringComparison.Ordinal);
        Assert.Contains("Invalid JSON arguments", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_tool_errors_are_marked_is_error_and_fed_back_to_the_model()
    {
        var handler = ScriptedHandler.Json(
            """
            {"choices":[{"message":{"role":"assistant","tool_calls":[{"id":"call_x","type":"function","function":{"name":"trial_balance","arguments":"{}"}}]}}]}
            """,
            """
            {"choices":[{"message":{"role":"assistant","content":"No book is open yet, so I cannot run a trial balance."}}]}
            """);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "Trial balance")], host);

        Assert.Equal("No book is open yet, so I cannot run a trial balance.", result.Reply);
        var tool = Assert.Single(result.ToolCalls);
        Assert.True(tool.IsError);
        Assert.Contains("\"isError\":true", tool.ResultText, StringComparison.Ordinal);
        Assert.Contains("No book selected", tool.ResultText, StringComparison.Ordinal);

        var toolMessage = Messages(Body(handler.Requests[1]))[^1];
        Assert.Equal("call_x", toolMessage.GetProperty("tool_call_id").GetString());
        var content = toolMessage.GetProperty("content").GetString()!;
        Assert.Contains("\"isError\":true", content, StringComparison.Ordinal);
        Assert.Contains("No book selected", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Http_error_includes_status_and_truncated_body_without_leaking_the_key()
    {
        var longBody = $"upstream rejected {TestKey} " + new string('x', 900);
        var handler = ScriptedHandler.Status(HttpStatusCode.Unauthorized, longBody);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var exception = await Assert.ThrowsAsync<AgentRequestException>(() =>
            client.SendAsync([new AgentChatMessage("user", "hi")], host));

        Assert.Equal(401, exception.StatusCode);
        Assert.Contains("HTTP 401", exception.Message, StringComparison.Ordinal);
        Assert.Contains("upstream rejected", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TestKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains("[redacted]", exception.Message, StringComparison.Ordinal);
        Assert.True(
            exception.Message.Length < 700,
            $"Expected a short error message, got {exception.Message.Length} characters.");
        Assert.DoesNotContain(new string('x', 600), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Network_failure_is_reported_without_leaking_the_key()
    {
        var handler = new ScriptedHandler((_, _) =>
            throw new HttpRequestException($"socket failed for {TestKey}"));
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var exception = await Assert.ThrowsAsync<AgentRequestException>(() =>
            client.SendAsync([new AgentChatMessage("user", "hi")], host));

        Assert.Contains("Could not reach the agent endpoint", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TestKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains("[redacted]", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_json_response_throws_a_clear_request_error()
    {
        var handler = ScriptedHandler.Status(HttpStatusCode.OK, "<html>not an api</html>");
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var exception = await Assert.ThrowsAsync<AgentRequestException>(() =>
            client.SendAsync([new AgentChatMessage("user", "hi")], host));

        Assert.Contains("invalid JSON", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(exception.StatusCode);
        Assert.DoesNotContain(TestKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Content_array_is_read_as_text_parts()
    {
        var handler = ScriptedHandler.Json(
            """
            {"choices":[{"message":{"content":[{"type":"text","text":"Hello"},{"type":"text","text":"world"}]}}]}
            """);
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "hi")], host);

        Assert.Equal("Hello\nworld", result.Reply);
    }

    [Fact]
    public async Task Loop_stops_after_the_maximum_number_of_tool_rounds()
    {
        const string loopingResponse =
            """{"choices":[{"message":{"role":"assistant","tool_calls":[{"id":"c1","type":"function","function":{"name":"list_recent_books","arguments":"{}"}}]}}]}""";
        var handler = ScriptedHandler.Json(Enumerable.Repeat(loopingResponse, 10).ToArray());
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(
            new ResolvedAgentSettings("http://localhost:11434/v1", null, "local"),
            http,
            maxToolRounds: 2);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);

        var result = await client.SendAsync([new AgentChatMessage("user", "loop")], host);

        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, result.ToolCalls.Count);
        Assert.Contains("2 tool rounds", result.Reply, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pre_cancelled_request_throws_operation_canceled_without_calling_handler()
    {
        var handler = ScriptedHandler.Json(
            """{"choices":[{"message":{"content":"never"}}]}""");
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.SendAsync([new AgentChatMessage("user", "hi")], host, cancellation.Token));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Cancellation_during_a_request_propagates()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new ScriptedHandler(async (_, cancellationToken) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return JsonResponse("""{"choices":[{"message":{"content":"never"}}]}""");
        });
        using var http = new HttpClient(handler);
        using var client = new OpenAiAgentClient(RemoteSettings(), http);
        await using var host = new BookToolHost(
            null,
            Path.Combine(TempDirectory(), "settings.json"),
            () => FixedToday);
        using var cancellation = new CancellationTokenSource();

        var send = client.SendAsync([new AgentChatMessage("user", "hi")], host, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send);
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _script;

        public ScriptedHandler(params Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>[] script)
        {
            _script = new Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>>(script);
        }

        public List<CapturedRequest> Requests { get; } = [];

        public static ScriptedHandler Json(params string[] bodies) =>
            new(bodies
                .Select<string, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>>(body =>
                    (_, _) => Task.FromResult(JsonResponse(body)))
                .ToArray());

        public static ScriptedHandler Status(HttpStatusCode status, string body) =>
            new((_, _) => Task.FromResult(JsonResponse(body, status, "text/plain")));

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            request.Headers.TryGetValues("x-api-key", out var apiKeyValues);
            request.Headers.TryGetValues("anthropic-version", out var anthropicVersions);
            Requests.Add(new CapturedRequest(
                request.Method,
                request.RequestUri,
                request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType,
                body,
                apiKeyValues?.FirstOrDefault(),
                anthropicVersions?.FirstOrDefault()));

            if (_script.Count == 0)
            {
                throw new InvalidOperationException("Scripted handler has no remaining responses.");
            }

            return await _script.Dequeue()(request, cancellationToken);
        }
    }

    private sealed record CapturedRequest(
        HttpMethod Method,
        Uri? Uri,
        string? Authorization,
        string? ContentType,
        string? Body,
        string? XApiKey = null,
        string? AnthropicVersion = null);
}
