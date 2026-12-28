using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TheBook.Agent;

/// <summary>
/// Strict argument reader: rejects unknown properties (against the tool's JSON
/// Schema), validates JSON types, parses ISO dates and enums, and reports clear
/// messages as <see cref="ToolInputException"/>.
/// </summary>
internal sealed class ToolArgs
{
    private static readonly JsonElement EmptyObject =
        JsonDocument.Parse("{}").RootElement.Clone();

    private readonly JsonElement _value;
    private readonly string _tool;
    private readonly IReadOnlyList<string> _allowed;

    private ToolArgs(JsonElement value, string tool, IReadOnlyList<string> allowed)
    {
        _value = value;
        _tool = tool;
        _allowed = allowed;
    }

    public static ToolArgs Create(JsonElement? arguments, ToolDefinition definition)
    {
        JsonElement value;
        if (arguments is null ||
            arguments.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            value = EmptyObject;
        }
        else
        {
            value = arguments.Value;
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new ToolInputException(
                    $"Arguments for tool '{definition.Name}' must be a JSON object.");
            }
        }

        var allowed = new List<string>();
        if (definition.InputSchema["properties"] is JsonObject properties)
        {
            foreach (var property in properties)
            {
                allowed.Add(property.Key);
            }
        }

        foreach (var property in value.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                var suffix = allowed.Count == 0
                    ? "This tool takes no arguments."
                    : $"Allowed arguments: {string.Join(", ", allowed)}.";
                throw new ToolInputException(
                    $"Unknown argument '{property.Name}' for tool '{definition.Name}'. {suffix}");
            }
        }

        if (definition.InputSchema["required"] is JsonArray required)
        {
            foreach (var item in required)
            {
                var name = item?.GetValue<string>();
                if (name is not null && !value.TryGetProperty(name, out _))
                {
                    throw new ToolInputException(
                        $"Missing required argument '{name}' for tool '{definition.Name}'.");
                }
            }
        }

        return new ToolArgs(value, definition.Name, allowed);
    }

    public string? OptionalString(string name)
    {
        if (!TryGetProvided(name, out var element))
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            throw Invalid(name, "a string");
        }

        var text = element.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public DateOnly? OptionalDate(string name)
    {
        var text = OptionalString(name);
        if (text is null)
        {
            return null;
        }

        if (!DateOnly.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            throw new ToolInputException(
                $"Invalid argument '{name}' for tool '{_tool}': expected an ISO date in " +
                $"yyyy-MM-dd format, got '{text}'.");
        }

        return date;
    }

    public bool OptionalBool(string name, bool defaultValue)
    {
        if (!TryGetProvided(name, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return element.GetBoolean();
        }

        throw Invalid(name, "a boolean (true or false)");
    }

    public int OptionalInt(string name, int defaultValue, int minimum, int maximum)
    {
        if (!TryGetProvided(name, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
        {
            throw Invalid(name, "an integer");
        }

        if (value < minimum || value > maximum)
        {
            throw new ToolInputException(
                $"Invalid argument '{name}' for tool '{_tool}': expected an integer between " +
                $"{minimum} and {maximum}, got {value}.");
        }

        return value;
    }

    public T? OptionalEnum<T>(string name)
        where T : struct, Enum
    {
        var text = OptionalString(name);
        if (text is null)
        {
            return null;
        }

        foreach (var candidate in Enum.GetValues<T>())
        {
            if (string.Equals(candidate.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        throw new ToolInputException(
            $"Invalid argument '{name}' for tool '{_tool}': expected one of " +
            $"{string.Join(", ", Enum.GetNames<T>())}, got '{text}'.");
    }

    public Guid? OptionalGuid(string name)
    {
        var text = OptionalString(name);
        if (text is null)
        {
            return null;
        }

        if (!Guid.TryParse(text, out var value))
        {
            throw new ToolInputException(
                $"Invalid argument '{name}' for tool '{_tool}': expected a GUID, got '{text}'.");
        }

        return value;
    }

    private bool TryGetProvided(string name, out JsonElement element)
    {
        if (_value.TryGetProperty(name, out element) && element.ValueKind != JsonValueKind.Null)
        {
            return true;
        }

        element = default;
        return false;
    }

    private ToolInputException Invalid(string name, string expected) =>
        new($"Invalid argument '{name}' for tool '{_tool}': expected {expected}.");
}
