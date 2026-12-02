using TheBook.Core;

namespace TheBook.Data.Tests;

public abstract class BookTest : IDisposable
{
    private readonly List<string> _directories = [];

    protected string TempBook()
    {
        return Path.Combine(TempDirectory(), "book.ledger");
    }

    protected string TempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "thebook-data-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return directory;
    }

    protected static BookSettings Settings() =>
        new("Test Books", "USD", 2, 1, new DateOnly(2026, 1, 1));

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
