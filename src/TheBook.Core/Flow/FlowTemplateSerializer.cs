using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheBook.Core.Flow;

/// <summary>
/// Serializes flow templates to and from the JSON definition format:
/// camelCase property names, string enums, <c>version</c> first, and the spec's
/// <c>kind</c>-discriminated binding shapes. Amounts are always integer minor units.
/// </summary>
public static class FlowTemplateSerializer
{
    internal static readonly JsonSerializerOptions Options = CreateOptions();

    public static string Serialize(FlowTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return JsonSerializer.Serialize(template, Options);
    }

    public static FlowTemplate Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize<FlowTemplate>(json, Options)
            ?? throw new JsonException("Flow template JSON was null.");
    }

    private static JsonSerializerOptions CreateOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new FlowVariableConverter(),
            new FlowAccountBindingConverter(),
            new FlowAmountBindingConverter(),
            new FlowDateBindingConverter(),
            // "debit"/"credit" lowercase; must precede the catch-all enum converter.
            new EnumNameConverter<DebitCredit>(value => value.ToString().ToLowerInvariant()),
            // "Journal", "Receipt", "Asset", ... PascalCase, as in the spec sketch.
            // Numeric enum tokens are not valid template JSON.
            new JsonStringEnumConverter(allowIntegerValues: false),
        }
    };
}

/// <summary>A string-only enum converter with a custom written name; reads case-insensitively.</summary>
internal sealed class EnumNameConverter<TEnum>(Func<TEnum, string> format) : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Expected a string value for {typeof(TEnum).Name}.");

        var text = reader.GetString()!;
        var name = Enum.GetNames<TEnum>()
            .FirstOrDefault(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase));
        return name is not null
            ? Enum.Parse<TEnum>(name)
            : throw new JsonException($"Unknown {typeof(TEnum).Name} value '{text}'.");
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        => writer.WriteStringValue(format(value));
}

internal sealed class FlowVariableConverter : JsonConverter<FlowVariable>
{
    public override FlowVariable Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected an object for a flow variable.");

        string? key = null, label = null, type = null, defaultValue = null;
        var required = true;
        var hasRequired = false;
        AccountType? accountType = null;
        Guid? parentAccountId = null;
        bool leafOnly = false, activeOnly = false, hasConstraint = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (key is null)
                    throw new JsonException("A flow variable must have a key.");
                if (type is null || int.TryParse(type, out _) ||
                    !Enum.TryParse<FlowVariableType>(type, ignoreCase: true, out var parsedType))
                    throw new JsonException($"Unknown flow variable type '{type ?? ""}'.");

                var constraint = hasConstraint
                    ? new AccountConstraint(accountType, parentAccountId, leafOnly, activeOnly)
                    : null;
                return new FlowVariable(key, label ?? key, parsedType, hasRequired ? required : true, defaultValue, constraint);
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Unexpected token in a flow variable.");

            var property = reader.GetString();
            reader.Read();
            switch (property)
            {
                case "key": key = reader.GetString(); break;
                case "label": label = reader.GetString(); break;
                case "type": type = reader.GetString(); break;
                case "required": required = reader.GetBoolean(); hasRequired = true; break;
                case "defaultValue": defaultValue = reader.GetString(); break;
                case "accountType": hasConstraint = true; accountType = ParseAccountType(reader.GetString()); break;
                case "parentAccountId": hasConstraint = true; parentAccountId = reader.GetGuid(); break;
                case "leafOnly": hasConstraint = true; leafOnly = reader.GetBoolean(); break;
                case "activeOnly": hasConstraint = true; activeOnly = reader.GetBoolean(); break;
                default: throw new JsonException($"Unknown property '{property}' in a flow variable.");
            }
        }

        throw new JsonException("Unterminated flow variable object.");
    }

    public override void Write(Utf8JsonWriter writer, FlowVariable value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("key", value.Key);
        writer.WriteString("label", value.Label);
        writer.WriteString("type", value.Type switch
        {
            FlowVariableType.Account => "account",
            FlowVariableType.Text => "text",
            FlowVariableType.Date => "date",
            FlowVariableType.Money => "money",
            _ => value.Type.ToString(),
        });
        writer.WriteBoolean("required", value.Required);
        if (value.DefaultValue is not null)
            writer.WriteString("defaultValue", value.DefaultValue);

        if (value.AccountConstraint is { } constraint)
        {
            if (constraint.AccountType is { } accountType)
                writer.WriteString("accountType", accountType.ToString());
            if (constraint.ParentAccountId is { } parentAccountId)
                writer.WriteString("parentAccountId", parentAccountId);
            writer.WriteBoolean("leafOnly", constraint.LeafOnly);
            writer.WriteBoolean("activeOnly", constraint.ActiveOnly);
        }

        writer.WriteEndObject();
    }

    private static AccountType? ParseAccountType(string? value)
        => value is null
            ? null
            : int.TryParse(value, out _)
                ? throw new JsonException($"Unknown account type '{value}'.")
                : Enum.TryParse<AccountType>(value, ignoreCase: true, out var parsed)
                    ? parsed
                    : throw new JsonException($"Unknown account type '{value}'.");
}

internal sealed class FlowAccountBindingConverter : JsonConverter<FlowAccountBinding>
{
    public override FlowAccountBinding Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected an object for an account binding.");

        string? kind = null, key = null;
        Guid? accountId = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                return kind switch
                {
                    "fixed" when accountId is { } => FlowAccountBinding.Fixed(accountId.Value),
                    "variable" when key is not null => FlowAccountBinding.Variable(key),
                    _ => throw new JsonException("Invalid account binding."),
                };

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Unexpected token in an account binding.");

            var property = reader.GetString();
            reader.Read();
            switch (property)
            {
                case "kind": kind = reader.GetString(); break;
                case "accountId": accountId = reader.GetGuid(); break;
                case "key": key = reader.GetString(); break;
                default: throw new JsonException($"Unknown property '{property}' in an account binding.");
            }
        }

        throw new JsonException("Unterminated account binding.");
    }

    public override void Write(Utf8JsonWriter writer, FlowAccountBinding value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.FixedAccountId is { } accountId)
        {
            writer.WriteString("kind", "fixed");
            writer.WriteString("accountId", accountId);
        }
        else
        {
            writer.WriteString("kind", "variable");
            writer.WriteString("key", value.VariableKey);
        }
        writer.WriteEndObject();
    }
}

internal sealed class FlowAmountBindingConverter : JsonConverter<FlowAmountBinding>
{
    public override FlowAmountBinding Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected an object for an amount binding.");

        string? kind = null, key = null;
        long? minorUnits = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                return kind switch
                {
                    "fixed" when minorUnits is { } => FlowAmountBinding.Fixed(minorUnits.Value),
                    "variable" when key is not null => FlowAmountBinding.Variable(key),
                    _ => throw new JsonException("Invalid amount binding."),
                };

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Unexpected token in an amount binding.");

            var property = reader.GetString();
            reader.Read();
            switch (property)
            {
                case "kind": kind = reader.GetString(); break;
                case "minorUnits":
                    if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var units))
                        throw new JsonException("Amount binding minorUnits must be an integer.");
                    minorUnits = units;
                    break;
                case "key": key = reader.GetString(); break;
                default: throw new JsonException($"Unknown property '{property}' in an amount binding.");
            }
        }

        throw new JsonException("Unterminated amount binding.");
    }

    public override void Write(Utf8JsonWriter writer, FlowAmountBinding value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.FixedMinorUnits is { } minorUnits)
        {
            writer.WriteString("kind", "fixed");
            writer.WriteNumber("minorUnits", minorUnits);
        }
        else
        {
            writer.WriteString("kind", "variable");
            writer.WriteString("key", value.VariableKey);
        }
        writer.WriteEndObject();
    }
}

internal sealed class FlowDateBindingConverter : JsonConverter<FlowDateBinding>
{
    public override FlowDateBinding Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected an object for a date binding.");

        string? kind = null, key = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                return kind is "variable" && key is not null
                    ? new FlowDateBinding(key)
                    : throw new JsonException("Invalid date binding.");

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Unexpected token in a date binding.");

            var property = reader.GetString();
            reader.Read();
            switch (property)
            {
                case "kind": kind = reader.GetString(); break;
                case "key": key = reader.GetString(); break;
                default: throw new JsonException($"Unknown property '{property}' in a date binding.");
            }
        }

        throw new JsonException("Unterminated date binding.");
    }

    public override void Write(Utf8JsonWriter writer, FlowDateBinding value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", "variable");
        writer.WriteString("key", value.VariableKey);
        writer.WriteEndObject();
    }
}
