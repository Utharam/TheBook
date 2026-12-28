namespace TheBook.Agent;

/// <summary>
/// Raised for invalid tool arguments (unknown names, wrong types, bad dates,
/// impossible ranges, or unknown accounts). The host turns it into an error
/// result instead of a protocol failure.
/// </summary>
public sealed class ToolInputException : Exception
{
    public ToolInputException(string message) : base(message)
    {
    }
}
