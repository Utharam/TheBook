namespace TheBook.Agent;

/// <summary>
/// One user or assistant message in the small conversation history kept by the
/// in-app Agent console. System and tool messages are built by
/// <see cref="OpenAiAgentClient"/> for each request.
/// </summary>
public sealed record AgentChatMessage(string Role, string Content);

/// <summary>A tool call requested by the model in an assistant response.</summary>
public sealed record AgentToolCall(string Id, string Name, string ArgumentsJson);

/// <summary>
/// One executed tool call: the model's request plus the result text sent back
/// to the model. <see cref="ResultText"/> is the exact tool-message content
/// (error results are wrapped and marked with <c>isError: true</c>).
/// </summary>
public sealed record AgentToolCallRecord(
    string Id,
    string ToolName,
    string ArgumentsJson,
    string ResultText,
    bool IsError);

/// <summary>
/// Final outcome of one chat request: the assistant's reply and every tool
/// call executed along the way, in order.
/// </summary>
public sealed record AgentChatResult(
    string Reply,
    IReadOnlyList<AgentToolCallRecord> ToolCalls);
