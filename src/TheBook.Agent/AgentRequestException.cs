namespace TheBook.Agent;

/// <summary>
/// Raised when an OpenAI-compatible chat endpoint fails: network failure,
/// non-success HTTP status, or an unusable response body. Messages include the
/// status code and a short, redacted body snippet, never the API key.
/// </summary>
public sealed class AgentRequestException : Exception
{
    public AgentRequestException(string message, int? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    /// <summary>HTTP status code when the endpoint answered with a non-success status.</summary>
    public int? StatusCode { get; }
}
