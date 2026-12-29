using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using TheBook.Core;
using TheBook.Data.Exceptions;

namespace TheBook.Data;

public sealed class BookSession : IAsyncDisposable
{
    private readonly BookFileLock? _fileLock;
    private bool _disposed;

    private BookSession(
        string path,
        BookSettings settings,
        SqliteConnection connection,
        BookFileLock? fileLock)
    {
        Path = path;
        Settings = settings;
        Connection = connection;
        _fileLock = fileLock;
    }

    public string Path { get; }

    public BookSettings Settings { get; private set; }

    public SqliteConnection Connection { get; }

    public static async Task<BookSession> CreateAsync(
        string path,
        BookSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);

        var fullPath = System.IO.Path.GetFullPath(path);
        var fileLock = new BookFileLock(fullPath);
        SqliteConnection? connection = null;

        try
        {
            connection = await SqliteConnectionFactory.OpenAsync(fullPath, cancellationToken);
            await MigrationRunner.ApplyAsync(connection, cancellationToken);
            await InsertBookAsync(connection, settings, cancellationToken);
            await ApplyCurrencySelectionAsync(connection, settings, cancellationToken);
            var storedSettings = await LoadSettingsAsync(connection, cancellationToken);

            return new BookSession(fullPath, storedSettings, connection, fileLock);
        }
        catch
        {
            try
            {
                if (connection is not null)
                {
                    await connection.DisposeAsync();
                }
            }
            finally
            {
                fileLock.Dispose();
            }

            throw;
        }
    }

    public static async Task<BookSession> OpenAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = System.IO.Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The book file does not exist.", fullPath);
        }

        var fileLock = new BookFileLock(fullPath);
        SqliteConnection? connection = null;

        try
        {
            connection = await SqliteConnectionFactory.OpenAsync(fullPath, cancellationToken);

            var version = await MigrationRunner.ReadSchemaVersionAsync(connection, cancellationToken);
            if (version > MigrationRunner.CurrentVersion)
            {
                throw new BookVersionException(
                    $"The book file uses schema version {version}, but this version of The Book supports " +
                    $"up to version {MigrationRunner.CurrentVersion}. Update The Book to open it.");
            }

            if (version < 1)
            {
                throw new InvalidOperationException(
                    $"The book file uses unsupported schema version {version}.");
            }

            // An older supported book is upgraded in place, one transaction per
            // pending migration, before any book settings or data are read.
            await MigrationRunner.ApplyAsync(connection, cancellationToken);
            var settings = await LoadSettingsAsync(connection, cancellationToken);

            return new BookSession(fullPath, settings, connection, fileLock);
        }
        catch
        {
            try
            {
                if (connection is not null)
                {
                    await connection.DisposeAsync();
                }
            }
            finally
            {
                fileLock.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Opens an existing book read-only. No <c>.ledger.lock</c> is taken and no write
    /// pragma is run, so the book can be inspected while the desktop app has it open
    /// and locked. Disposal only closes this connection; any other session's lock is
    /// untouched.
    /// </summary>
    public static async Task<BookSession> OpenReadOnlyAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = System.IO.Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The book file does not exist.", fullPath);
        }

        SqliteConnection? connection = null;
        try
        {
            connection = await SqliteConnectionFactory.OpenReadOnlyAsync(fullPath, cancellationToken);

            var version = await MigrationRunner.ReadSchemaVersionAsync(connection, cancellationToken);
            if (version > MigrationRunner.CurrentVersion)
            {
                throw new BookVersionException(
                    $"The book file uses schema version {version}, but this version of The Book supports " +
                    $"up to version {MigrationRunner.CurrentVersion}. Update The Book to open it.");
            }

            if (version < MigrationRunner.CurrentVersion)
            {
                throw new InvalidOperationException(
                    $"The book file uses schema version {version}, but this version of The Book requires " +
                    $"schema version {MigrationRunner.CurrentVersion}. Open it in The Book to upgrade it " +
                    "before using read-only access.");
            }

            var settings = await LoadSettingsAsync(connection, cancellationToken);
            return new BookSession(fullPath, settings, connection, fileLock: null);
        }
        catch
        {
            if (connection is not null)
            {
                await connection.DisposeAsync();
            }

            throw;
        }
    }

    /// <summary>Reloads the book settings after an in-place update.</summary>
    public async Task RefreshSettingsAsync(CancellationToken cancellationToken = default) =>
        Settings = await LoadSettingsAsync(Connection, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            await Connection.DisposeAsync();
        }
        finally
        {
            _fileLock?.Dispose();
        }
    }

    private static async Task InsertBookAsync(
        SqliteConnection connection,
        BookSettings settings,
        CancellationToken cancellationToken)
    {
        var bookExists = await connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                "SELECT COUNT(*) FROM book;",
                cancellationToken: cancellationToken));

        if (bookExists > 0)
        {
            throw new InvalidOperationException(
                "The book file already contains a book. Open it instead of creating it.");
        }

        await connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO book (
                    id,
                    name,
                    legal_name,
                    base_currency,
                    decimal_places,
                    fiscal_year_start_month,
                    books_start_date,
                    created_at)
                VALUES (
                    @id,
                    @name,
                    NULL,
                    @currency,
                    @decimalPlaces,
                    @fiscalYearStartMonth,
                    @booksStartDate,
                    @createdAt);
                """,
                new
                {
                    id = Guid.NewGuid().ToString("N"),
                    name = settings.Name,
                    currency = settings.Currency,
                    decimalPlaces = settings.DecimalPlaces,
                    fiscalYearStartMonth = settings.FiscalYearStartMonth,
                    booksStartDate = settings.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    createdAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                },
                cancellationToken: cancellationToken));
    }

    private static async Task ApplyCurrencySelectionAsync(
        SqliteConnection connection,
        BookSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.EnabledCurrencies is null)
        {
            return; // All seeded default currencies stay enabled.
        }

        var baseCode = CurrencyCatalog.NormalizeCode(settings.Currency) ?? settings.Currency.ToUpperInvariant();
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { baseCode };
        foreach (var raw in settings.EnabledCurrencies)
        {
            if (CurrencyCatalog.NormalizeCode(raw) is { } code)
            {
                selected.Add(code);
            }
        }

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE currencies SET is_enabled = 0;",
                cancellationToken: cancellationToken));

        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        foreach (var code in selected)
        {
            var catalog = CurrencyCatalog.FindDefault(code);
            var isBase = string.Equals(code, baseCode, StringComparison.OrdinalIgnoreCase);
            var decimals = isBase ? settings.DecimalPlaces : catalog?.DecimalPlaces ?? 2;
            var name = catalog?.Name ?? code;
            await connection.ExecuteAsync(
                new CommandDefinition(
                    """
                    INSERT INTO currencies (
                        code, name, decimal_places, is_enabled, is_default, created_at, updated_at)
                    VALUES (@code, @name, @decimals, 1, @isDefault, @now, @now)
                    ON CONFLICT(code) DO UPDATE SET
                        is_enabled = 1,
                        decimal_places = CASE WHEN @isBase = 1 THEN @decimals ELSE decimal_places END,
                        updated_at = @now;
                    """,
                    new
                    {
                        code,
                        name,
                        decimals,
                        isDefault = catalog is not null ? 1 : 0,
                        isBase = isBase ? 1 : 0,
                        now,
                    },
                    cancellationToken: cancellationToken));
        }
    }

    private static async Task<BookSettings> LoadSettingsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT name, base_currency, decimal_places, fiscal_year_start_month, books_start_date
            FROM book
            LIMIT 1;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidDataException("The book file does not contain a book record.");
        }

        return new BookSettings(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetInt32(2),
            reader.GetInt32(3),
            DateOnly.ParseExact(reader.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }
}
