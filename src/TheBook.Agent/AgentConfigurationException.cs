namespace TheBook.Agent;

/// <summary>
/// Raised when the agent chat client cannot be used as configured (invalid
/// endpoint, or a missing API key for a remote endpoint). The message is
/// actionable for the user and never contains the API key.
/// </summary>
public sealed class AgentConfigurationException : Exception
{
    public AgentConfigurationException(string message, bool isMissingApiKey = false)
        : base(message)
    {
        IsMissingApiKey = isMissingApiKey;
    }

    /// <summary>True when the only problem is a missing API key for a remote endpoint.</summary>
    public bool IsMissingApiKey { get; }
}
