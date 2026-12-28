using System.Text.Encodings.Web;
using System.Text.Json;

namespace TheBook.Agent;

internal static class AgentJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(object value) => JsonSerializer.Serialize(value, Options);
}
