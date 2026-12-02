using TheBook.Data.Exceptions;

namespace TheBook.Data;

public sealed class BookFileLock : IDisposable
{
    private FileStream? _stream;

    public BookFileLock(string bookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookPath);

        LockPath = bookPath + ".lock";
        try
        {
            _stream = new FileStream(
                LockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
        }
        catch (IOException ex)
        {
            throw new BookLockedException(
                $"The book file is already open in another session: {bookPath}",
                ex);
        }
    }

    public string LockPath { get; }

    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
