namespace TheBook.Data.Exceptions;

public sealed class BookVersionException : Exception
{
    public BookVersionException(string message) : base(message)
    {
    }
}
