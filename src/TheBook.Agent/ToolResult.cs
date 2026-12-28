namespace TheBook.Agent;

/// <summary>
/// Result of executing an agent tool: JSON text plus an error flag. Error
/// results carry JSON too (<c>{"error":"..."}</c>) so callers always parse the
/// same way.
/// </summary>
public sealed record ToolResult(string Text, bool IsError)
{
    public static ToolResult Success(string json) => new(json, false);

    public static ToolResult Error(string message) =>
        new(AgentJson.Serialize(new { error = message }), true);
}
