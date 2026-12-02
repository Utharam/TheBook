using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheBook.Core.Flow;

/// <summary>
/// Serializes typed flow inputs to and from the JSON stored in <c>flow_runs.inputs_json</c>.
/// </summary>
public static class FlowInputsSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(FlowInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return JsonSerializer.Serialize(inputs, Options);
    }

    public static FlowInputs Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var inputs = JsonSerializer.Deserialize<FlowInputs>(json, Options)
            ?? throw new JsonException("Flow inputs JSON was null.");

        return inputs.Accounts is not null && inputs.Texts is not null
            && inputs.Dates is not null && inputs.MoneyMinor is not null
            ? inputs
            : new FlowInputs(
                inputs.Accounts ?? new Dictionary<string, Guid>(),
                inputs.Texts ?? new Dictionary<string, string>(),
                inputs.Dates ?? new Dictionary<string, DateOnly>(),
                inputs.MoneyMinor ?? new Dictionary<string, long>());
    }
}
