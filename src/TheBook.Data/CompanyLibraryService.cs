using System.Runtime.InteropServices;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;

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
    /// Creates a new, unseeded book file and atomically imports a validated
    /// Tally plan into it. Existing files are never overwritten, and any
    /// failure removes the newly created file without tracking it.
    /// </summary>
    public async Task<BookSession> CreateFromTallyAsync(
        string path,
        BookSettings settings,
        TallyImportPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(plan);

        var fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath))
        {
            throw new IOException($"The book file already exists: {fullPath}");
        }

        var session = await BookSession.CreateAsync(fullPath, settings, cancellationToken);
        try
        {
            var result = await TallyXmlImporter.ImportAsync(session, plan, cancellationToken);
            if (!result.Success)
            {
                throw new InvalidOperationException(
                    "The Tally XML import failed: " + string.Join(" ", result.Errors));
            }

            await TrackAsync(session.Path, settings.Name, cancellationToken);
            return session;
        }
        catch
        {
            try
            {
                await session.DisposeAsync();
            }
            finally
            {
                DeleteNewBookFiles(session.Path);
            }

            throw;
        }
    }

    /// <summary>
    /// Creates a new book file and imports Tally masters/transactions through
    /// the streaming pipeline. Existing books are never overwritten, and any
    /// failure or cancellation removes the new file and its SQLite sidecars.
    /// </summary>
    public async Task<BookSession> CreateFromTallyAsync(
        string path,
        BookSettings settings,
        TallyMasterExport masters,
        string transactionsPath,
        TallyImportOptions options,
        IProgress<TallyImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);
        ArgumentNullException.ThrowIfNull(options);

        var fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath))
        {
            throw new IOException($"The book file already exists: {fullPath}");
        }

        var session = await BookSession.CreateAsync(fullPath, settings, cancellationToken);
        try
        {
            var result = await TallyXmlStreamingImporter.ImportIntoNewBookAsync(
                session,
                masters,
                transactionsPath,
                options,
                progress,
                cancellationToken);
            if (!result.Success)
            {
                throw new InvalidOperationException(
                    "The Tally XML import failed: " + string.Join(" ", result.Errors));
            }

            await TrackAsync(session.Path, settings.Name, cancellationToken);
            return session;
        }
        catch
        {
            try
            {
                await session.DisposeAsync();
            }
            finally
            {
                DeleteNewBookFiles(session.Path);
            }

            throw;
        }
    }

    private static void DeleteNewBookFiles(string bookPath)
    {
        foreach (var candidate in new[] { bookPath, bookPath + "-wal", bookPath + "-shm", bookPath + ".lock" })
        {
            try
            {
                if (File.Exists(candidate))
                {
                    File.Delete(candidate);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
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

    /// <summary>Opens a password-protected book with the supplied profile credentials.</summary>
    public async Task<BookSession> OpenEncryptedAsync(
        string path,
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var session = await BookSession.OpenEncryptedAsync(path, username, password, cancellationToken);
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
