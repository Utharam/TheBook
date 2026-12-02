using System.Runtime.InteropServices;
using TheBook.Core;

namespace TheBook.Data;

/// <summary>
/// A recent book entry recorded in the company library.
/// </summary>
public sealed record RecentBook(string Path, string Name, DateTimeOffset LastOpened);

/// <summary>
/// Persists the list of recently opened books inside the app-wide settings
/// file (settings.json), sharing one store with the theme. The file location
/// is supplied by the caller so the store stays testable and free of
/// user-profile assumptions.
/// </summary>
public sealed class RecentBooksStore
{
    private readonly AppSettingsStore _settings;

    public RecentBooksStore(AppSettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    public RecentBooksStore(string filePath)
        : this(new AppSettingsStore(filePath))
    {
    }

    public async Task<IReadOnlyList<RecentBook>> LoadAsync(CancellationToken cancellationToken = default) =>
        (await _settings.LoadAsync(cancellationToken)).RecentBooks;

    public Task SaveAsync(IReadOnlyList<RecentBook> books, CancellationToken cancellationToken = default) =>
        _settings.MutateAsync(
            current => current with { RecentBooks = books },
            cancellationToken);
}

/// <summary>
/// Creates, opens, and tracks book files. <see cref="BookSession"/> remains
/// the only owner of an open book; this service is a thin façade over it that
/// additionally maintains the recent list in the company library.
/// </summary>
public sealed class CompanyLibraryService
{
    private readonly RecentBooksStore _recentBooks;

    public CompanyLibraryService(RecentBooksStore recentBooks)
    {
        ArgumentNullException.ThrowIfNull(recentBooks);
        _recentBooks = recentBooks;
    }

    /// <summary>
    /// Creates a new book file and returns its open session.
    /// </summary>
    public async Task<BookSession> CreateAsync(
        string path,
        BookSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);

        var session = await BookSession.CreateAsync(path, settings, cancellationToken);
        try
        {
            await StarterChartOfAccounts.SeedAsync(session, cancellationToken);
            await SampleFlows.SeedAsync(session, cancellationToken);
            await TrackAsync(session.Path, settings.Name, cancellationToken);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens an existing book file and returns its session.
    /// </summary>
    public async Task<BookSession> OpenAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var session = await BookSession.OpenAsync(path, cancellationToken);
        try
        {
            await TrackAsync(session.Path, session.Settings.Name, cancellationToken);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    public async Task<IReadOnlyList<RecentBook>> GetRecentAsync(CancellationToken cancellationToken = default)
    {
        var books = await _recentBooks.LoadAsync(cancellationToken);
        return books
            .OrderByDescending(book => book.LastOpened)
            .ToList();
    }

    public async Task RemoveRecentAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var books = (await _recentBooks.LoadAsync(cancellationToken))
            .Where(book => !SamePath(book.Path, path))
            .ToList();
        await _recentBooks.SaveAsync(books, cancellationToken);
    }

    private async Task TrackAsync(string path, string name, CancellationToken cancellationToken)
    {
        var books = (await _recentBooks.LoadAsync(cancellationToken))
            .Where(book => !SamePath(book.Path, path))
            .ToList();
        books.Add(new RecentBook(Path.GetFullPath(path), name, DateTimeOffset.UtcNow));
        await _recentBooks.SaveAsync(books, cancellationToken);
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);
}
