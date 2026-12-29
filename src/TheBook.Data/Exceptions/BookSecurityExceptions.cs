namespace TheBook.Data.Exceptions;

/// <summary>
/// Raised when a book has a security sidecar (.ledger.auth) and cannot be
/// opened without a profile and password.
/// </summary>
public sealed class BookPasswordRequiredException : Exception
{
    public BookPasswordRequiredException(string message) : base(message)
    {
    }

    public BookPasswordRequiredException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>Raised when a profile name or password could not unlock the book key.</summary>
public sealed class InvalidBookPasswordException : Exception
{
    public InvalidBookPasswordException(string message) : base(message)
    {
    }

    public InvalidBookPasswordException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
