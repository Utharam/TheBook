using System.Text.Json.Nodes;

namespace TheBook.Agent;

/// <summary>
/// Describes one read-only agent tool: its protocol name, a human/LLM-facing
/// description, and a JSON Schema object for its arguments. Callers must treat
/// <see cref="InputSchema"/> as read-only.
/// </summary>
public sealed record ToolDefinition(string Name, string Description, JsonObject InputSchema);
