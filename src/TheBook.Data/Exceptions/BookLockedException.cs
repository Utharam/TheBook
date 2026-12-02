namespace TheBook.Data.Exceptions;

public sealed class BookLockedException : Exception
{
    public BookLockedException(string message) : base(message)
    {
    }

    public BookLockedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
