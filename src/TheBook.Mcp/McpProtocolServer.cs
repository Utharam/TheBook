using System.Text.Encodings.Web;
using System.Text.Json;
using TheBook.Agent;

namespace TheBook.Mcp;

/// <summary>
/// Newline-delimited JSON-RPC 2.0 Model Context Protocol server over arbitrary
/// text streams. Stdout (the output writer) carries only JSON-RPC messages;
/// optional diagnostics go to a separate writer (stderr in the console app).
/// </summary>
public sealed class McpProtocolServer
{
    /// <summary>Protocol version returned when the client does not ask for one.</summary>
    public const string DefaultProtocolVersion = "2024-11-05";

    private const string ServerName = "thebook-mcp";
    private const string ServerVersion = "1.0.0";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonElement EmptyObject =
        JsonDocument.Parse("{}").RootElement.Clone();

    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly BookToolHost _host;
    private readonly TextWriter? _diagnostics;

    public McpProtocolServer(
        TextReader input,
        TextWriter output,
        BookToolHost host,
        TextWriter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(host);
        _input = input;
        _output = output;
        _host = host;
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// Reads messages line by line until end of input, writing one compact JSON
    /// response line per request and nothing for notifications. Blank lines are
    /// ignored.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            string? line;
            try
            {
                line = await _input.ReadLineAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (line is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var response = await HandleLineAsync(line, cancellationToken);
            if (response is null)
            {
                continue;
            }

            await _output.WriteAsync(response);
            await _output.WriteAsync("\n");
            await _output.FlushAsync();
        }
    }

    /// <summary>
    /// Handles one JSON-RPC line and returns the response JSON, or null for
    /// notifications (and blank lines) that must not receive a reply.
    /// </summary>
    public async Task<string?> HandleLineAsync(
        string line,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException ex)
        {
            return ErrorResponse(null, -32700, "Parse error: " + ex.Message);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ErrorResponse(null, -32600, "Invalid Request: expected a JSON object.");
            }

            var hasId = root.TryGetProperty("id", out var rawId);
            JsonElement? id = null;
            if (hasId)
            {
                if (rawId.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null))
                {
                    return ErrorResponse(
                        null,
                        -32600,
                        "Invalid Request: 'id' must be a string, number, or null.");
                }

                id = rawId.Clone();
            }

            if (!root.TryGetProperty("jsonrpc", out var version) ||
                version.ValueKind != JsonValueKind.String ||
                version.GetString() != "2.0")
            {
                return ErrorResponse(id, -32600, "Invalid Request: 'jsonrpc' must be \"2.0\".");
            }

            if (!root.TryGetProperty("method", out var methodElement) ||
                methodElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(methodElement.GetString()))
            {
                return ErrorResponse(id, -32600, "Invalid Request: 'method' must be a non-empty string.");
            }

            var method = methodElement.GetString()!;

            // JSON-RPC notifications (no id member) never receive a response,
            // including notifications/initialized and unknown notifications.
            if (!hasId)
            {
                return null;
            }

            JsonElement? parameters = null;
            if (root.TryGetProperty("params", out var paramsElement))
            {
                parameters = paramsElement.Clone();
            }

            try
            {
                return method switch
                {
                    "initialize" => HandleInitialize(id, parameters),
                    "notifications/initialized" => SuccessResponse(id, new { }),
                    "ping" => SuccessResponse(id, new { }),
                    "tools/list" => HandleToolsList(id, parameters),
                    "tools/call" => await HandleToolsCallAsync(id, parameters, cancellationToken),
                    _ => ErrorResponse(id, -32601, $"Method not found: {method}"),
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _diagnostics?.WriteLine($"MCP internal error for '{method}': {ex.Message}");
                return ErrorResponse(id, -32603, "Internal error: " + ex.Message);
            }
        }
    }

    private static string HandleInitialize(JsonElement? id, JsonElement? parameters)
    {
        if (!TryGetParams(parameters, out var args, out var error))
        {
            return ErrorResponse(id, -32602, error!);
        }

        var clientVersion = default(string);
        if (args.TryGetProperty("protocolVersion", out var versionElement) &&
            versionElement.ValueKind == JsonValueKind.String)
        {
            clientVersion = versionElement.GetString();
        }

        var protocolVersion = string.IsNullOrWhiteSpace(clientVersion)
            ? DefaultProtocolVersion
            : clientVersion!;

        return SuccessResponse(id, new
        {
            protocolVersion,
            capabilities = new
            {
                tools = new { },
            },
            serverInfo = new
            {
                name = ServerName,
                version = ServerVersion,
            },
        });
    }

    private static string HandleToolsList(JsonElement? id, JsonElement? parameters)
    {
        if (!TryGetParams(parameters, out _, out var error))
        {
            return ErrorResponse(id, -32602, error!);
        }

        var tools = ToolCatalog.Tools
            .Select(tool => new
            {
                name = tool.Name,
                description = tool.Description,
                inputSchema = tool.InputSchema,
            })
            .ToList();

        return SuccessResponse(id, new { tools });
    }

    private async Task<string> HandleToolsCallAsync(
        JsonElement? id,
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        if (!TryGetParams(parameters, out var args, out var error))
        {
            return ErrorResponse(id, -32602, error!);
        }

        if (!args.TryGetProperty("name", out var nameElement) ||
            nameElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(nameElement.GetString()))
        {
            return ErrorResponse(id, -32602, "Invalid params: 'name' must be a non-empty string.");
        }

        var name = nameElement.GetString()!;
        var toolArguments = EmptyObject;
        if (args.TryGetProperty("arguments", out var argumentsElement))
        {
            if (argumentsElement.ValueKind == JsonValueKind.Object)
            {
                toolArguments = argumentsElement;
            }
            else if (argumentsElement.ValueKind != JsonValueKind.Null)
            {
                return ErrorResponse(id, -32602, "Invalid params: 'arguments' must be an object.");
            }
        }

        if (!ToolCatalog.TryGet(name, out _))
        {
            return ErrorResponse(id, -32602, $"Invalid params: unknown tool '{name}'.");
        }

        var result = await _host.ExecuteAsync(name, toolArguments, cancellationToken);
        return SuccessResponse(id, new
        {
            content = new[]
            {
                new
                {
                    type = "text",
                    text = result.Text,
                },
            },
            isError = result.IsError,
        });
    }

    private static bool TryGetParams(
        JsonElement? parameters,
        out JsonElement args,
        out string? error)
    {
        if (parameters is null || parameters.Value.ValueKind == JsonValueKind.Null)
        {
            args = EmptyObject;
            error = null;
            return true;
        }

        if (parameters.Value.ValueKind != JsonValueKind.Object)
        {
            args = default;
            error = "Invalid params: 'params' must be an object.";
            return false;
        }

        args = parameters.Value;
        error = null;
        return true;
    }

    private static string SuccessResponse(JsonElement? id, object result) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }, JsonOptions);

    private static string ErrorResponse(JsonElement? id, int code, string message) =>
        JsonSerializer.Serialize(
            new
            {
                jsonrpc = "2.0",
                id,
                error = new
                {
                    code,
                    message,
                },
            },
            JsonOptions);
}
