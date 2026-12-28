using System.Globalization;
using System.Text.Json;
using TheBook.Mcp;

namespace TheBook.Agent.Tests;

public sealed class McpProtocolServerTests : ToolTestBase
{
    private static McpProtocolServer NewServer(BookToolHost host, TextWriter? diagnostics = null) =>
        new(
            new StringReader(string.Empty),
            new StringWriter(CultureInfo.InvariantCulture),
            host,
            diagnostics);

    private static async Task<JsonElement> RequestAsync(McpProtocolServer server, string request)
    {
        var response = await server.HandleLineAsync(request);
        Assert.NotNull(response);
        using var document = JsonDocument.Parse(response!);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Initialize_echoes_protocol_version_and_advertises_tools_capability()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(
            server,
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");

        Assert.Equal("2.0", json.GetProperty("jsonrpc").GetString());
        Assert.Equal(1, json.GetProperty("id").GetInt32());
        Assert.False(json.TryGetProperty("error", out _));
        var result = json.GetProperty("result");
        Assert.Equal("2025-03-26", result.GetProperty("protocolVersion").GetString());
        var tools = result.GetProperty("capabilities").GetProperty("tools");
        Assert.Equal(JsonValueKind.Object, tools.ValueKind);
        Assert.Empty(tools.EnumerateObject());
        Assert.Equal("thebook-mcp", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.False(string.IsNullOrWhiteSpace(result.GetProperty("serverInfo").GetProperty("version").GetString()));
    }

    [Fact]
    public async Task Initialize_defaults_protocol_version_and_preserves_string_id()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(server, """{"jsonrpc":"2.0","id":"abc","method":"initialize"}""");

        Assert.Equal("abc", json.GetProperty("id").GetString());
        Assert.Equal("2024-11-05", json.GetProperty("result").GetProperty("protocolVersion").GetString());
    }

    [Fact]
    public async Task Notifications_and_blank_lines_get_no_response()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        Assert.Null(await server.HandleLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Null(await server.HandleLineAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":1}}"""));
        Assert.Null(await server.HandleLineAsync("""{"jsonrpc":"2.0","method":"unknown/notification"}"""));
        Assert.Null(await server.HandleLineAsync("   "));
    }

    [Fact]
    public async Task Ping_returns_empty_result()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(server, """{"jsonrpc":"2.0","id":2,"method":"ping"}""");

        Assert.Equal(2, json.GetProperty("id").GetInt32());
        var result = json.GetProperty("result");
        Assert.Equal(JsonValueKind.Object, result.ValueKind);
        Assert.Empty(result.EnumerateObject());
    }

    [Fact]
    public async Task Tools_list_returns_catalog_with_schemas()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(server, """{"jsonrpc":"2.0","id":3,"method":"tools/list","params":{}}""");

        var tools = json.GetProperty("result").GetProperty("tools");
        Assert.Equal(ToolCatalog.Tools.Count, tools.GetArrayLength());
        Assert.Equal(
            ToolCatalog.Tools.Select(tool => tool.Name).ToArray(),
            tools.EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).ToArray());
        foreach (var tool in tools.EnumerateArray())
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString()));
            var schema = tool.GetProperty("inputSchema");
            Assert.Equal("object", schema.GetProperty("type").GetString());
            Assert.Equal(JsonValueKind.Object, schema.GetProperty("properties").ValueKind);
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        }
    }

    [Fact]
    public async Task Tools_call_success_returns_text_content_and_is_error_false()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(
            server,
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"book_summary","arguments":{}}}""");

        Assert.False(json.TryGetProperty("error", out _));
        var result = json.GetProperty("result");
        Assert.False(result.GetProperty("isError").GetBoolean());
        var content = result.GetProperty("content");
        Assert.Equal(1, content.GetArrayLength());
        Assert.Equal("text", content[0].GetProperty("type").GetString());
        using var inner = JsonDocument.Parse(content[0].GetProperty("text").GetString()!);
        Assert.Equal("Test Books", inner.RootElement.GetProperty("name").GetString());
        Assert.Equal(63000, inner.RootElement.GetProperty("totals").GetProperty("assetsMinor").GetInt64());

        // Arguments may be omitted entirely for a no-argument tool.
        var omitted = await RequestAsync(
            server,
            """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"list_accounts"}}""");
        var omittedResult = omitted.GetProperty("result");
        Assert.False(omittedResult.GetProperty("isError").GetBoolean());
        using var listDocument = JsonDocument.Parse(omittedResult.GetProperty("content")[0].GetProperty("text").GetString()!);
        Assert.Equal(5, listDocument.RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Tools_call_tool_argument_errors_return_is_error_true_content()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(
            server,
            """{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"list_accounts","arguments":{"bogus":true}}}""");

        Assert.False(json.TryGetProperty("error", out _));
        var result = json.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        using var inner = JsonDocument.Parse(text);
        Assert.Contains(
            "Unknown argument 'bogus'",
            inner.RootElement.GetProperty("error").GetString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tools_call_without_a_book_returns_helpful_error_but_recent_books_still_works()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var summary = await RequestAsync(
            server,
            """{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"book_summary"}}""");
        var summaryResult = summary.GetProperty("result");
        Assert.True(summaryResult.GetProperty("isError").GetBoolean());
        var summaryText = summaryResult.GetProperty("content")[0].GetProperty("text").GetString()!;
        using (var inner = JsonDocument.Parse(summaryText))
        {
            var error = inner.RootElement.GetProperty("error").GetString()!;
            Assert.Contains("--book", error, StringComparison.Ordinal);
            Assert.Contains("THEBOOK_BOOK", error, StringComparison.Ordinal);
        }

        var recent = await RequestAsync(
            server,
            """{"jsonrpc":"2.0","id":8,"method":"tools/call","params":{"name":"list_recent_books","arguments":{}}}""");
        var recentResult = recent.GetProperty("result");
        Assert.False(recentResult.GetProperty("isError").GetBoolean());
        using var recentDocument = JsonDocument.Parse(
            recentResult.GetProperty("content")[0].GetProperty("text").GetString()!);
        Assert.Equal(0, recentDocument.RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Unknown_method_returns_method_not_found_with_id()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(server, """{"jsonrpc":"2.0","id":9,"method":"resources/list"}""");

        Assert.Equal(9, json.GetProperty("id").GetInt32());
        Assert.Equal(-32601, json.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Contains("Method not found", json.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_json_returns_parse_error_with_null_id()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        var json = await RequestAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":");

        Assert.Equal(JsonValueKind.Null, json.GetProperty("id").ValueKind);
        Assert.Equal(-32700, json.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Contains("Parse error", json.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_params_and_invalid_requests_use_standard_error_codes()
    {
        await using var host = new BookToolHost(null, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var server = NewServer(host);

        async Task<int> ErrorCodeFor(string request, int expectedId)
        {
            var json = await RequestAsync(server, request);
            Assert.Equal(expectedId, json.GetProperty("id").GetInt32());
            return json.GetProperty("error").GetProperty("code").GetInt32();
        }

        Assert.Equal(
            -32602,
            await ErrorCodeFor("""{"jsonrpc":"2.0","id":11,"method":"tools/list","params":[]}""", 11));
        Assert.Equal(
            -32602,
            await ErrorCodeFor("""{"jsonrpc":"2.0","id":12,"method":"tools/call","params":{}}""", 12));
        Assert.Equal(
            -32602,
            await ErrorCodeFor("""{"jsonrpc":"2.0","id":13,"method":"tools/call","params":{"name":"list_accounts","arguments":[]}}""", 13));
        Assert.Equal(
            -32602,
            await ErrorCodeFor("""{"jsonrpc":"2.0","id":14,"method":"tools/call","params":{"name":"does_not_exist"}}""", 14));
        Assert.Equal(
            -32602,
            await ErrorCodeFor("""{"jsonrpc":"2.0","id":15,"method":"initialize","params":[]}""", 15));

        var notObject = await RequestAsync(server, "[]");
        Assert.Equal(-32600, notObject.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(JsonValueKind.Null, notObject.GetProperty("id").ValueKind);

        var wrongVersion = await RequestAsync(server, """{"jsonrpc":"1.0","id":16,"method":"ping"}""");
        Assert.Equal(-32600, wrongVersion.GetProperty("error").GetProperty("code").GetInt32());

        var missingMethod = await RequestAsync(server, """{"jsonrpc":"2.0","id":17}""");
        Assert.Equal(-32600, missingMethod.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Run_loop_emits_one_compact_json_line_per_request_only()
    {
        var path = TempBook();
        await CreateSeededBookAsync(path);
        await using var host = new BookToolHost(path, Path.Combine(TempDirectory(), "settings.json"), () => FixedToday);
        var inputLines = new[]
        {
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05"}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            "",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":",
            """{"jsonrpc":"2.0","id":"p","method":"ping"}""",
        };
        var input = new StringReader(string.Join("\n", inputLines));
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var diagnostics = new StringWriter(CultureInfo.InvariantCulture);
        var server = new McpProtocolServer(input, output, host, diagnostics);

        await server.RunAsync();

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
        foreach (var line in lines)
        {
            Assert.DoesNotContain('\r', line);
            using var document = JsonDocument.Parse(line);
            Assert.Equal("2.0", document.RootElement.GetProperty("jsonrpc").GetString());
        }

        using var first = JsonDocument.Parse(lines[0]);
        Assert.Equal(1, first.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("2024-11-05", first.RootElement.GetProperty("result").GetProperty("protocolVersion").GetString());
        using var second = JsonDocument.Parse(lines[1]);
        Assert.Equal(2, second.RootElement.GetProperty("id").GetInt32());
        Assert.Equal(9, second.RootElement.GetProperty("result").GetProperty("tools").GetArrayLength());
        using var third = JsonDocument.Parse(lines[2]);
        Assert.Equal(-32700, third.RootElement.GetProperty("error").GetProperty("code").GetInt32());
        using var fourth = JsonDocument.Parse(lines[3]);
        Assert.Equal("p", fourth.RootElement.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Object, fourth.RootElement.GetProperty("result").ValueKind);
        Assert.Equal(string.Empty, diagnostics.ToString());
    }
}
