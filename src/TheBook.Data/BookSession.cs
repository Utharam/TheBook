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
    private string? _cipherPassphrase;

    private BookSession(
        string path,
        BookSettings settings,
        SqliteConnection connection,
        BookFileLock? fileLock,
        string? cipherPassphrase = null,
        string? profileName = null)
    {
        Path = path;
        Settings = settings;
        Connection = connection;
        _fileLock = fileLock;
        _cipherPassphrase = cipherPassphrase;
        ProfileName = profileName;
    }

    public string Path { get; }

    public BookSettings Settings { get; private set; }

    public SqliteConnection Connection { get; }

    /// <summary>True when this session opened or encrypted the book with a password.</summary>
    public bool IsEncrypted => _cipherPassphrase is not null;

    /// <summary>The profile that unlocked this session, when the book is protected.</summary>
    public string? ProfileName { get; private set; }

    /// <summary>SQLCipher passphrase for the current session; never written to disk.</summary>
    internal string? CipherPassphrase => _cipherPassphrase;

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

        if (BookSecurityStore.IsProtected(fullPath))
        {
            throw new BookPasswordRequiredException(
                "This book is protected. Enter a profile name and password to open it.");
        }

        return await OpenCoreAsync(fullPath, passphrase: null, profileName: null, readOnly: false, cancellationToken);
    }

    /// <summary>
    /// Opens a password-protected book by unwrapping its data key with the
    /// supplied profile credentials.
    /// </summary>
    public static async Task<BookSession> OpenEncryptedAsync(
        string path,
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = System.IO.Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The book file does not exist.", fullPath);
        }

        var envelope = await BookSecurityStore.ReadEnvelopeAsync(fullPath, cancellationToken);
        if (envelope is null)
        {
            return await OpenCoreAsync(fullPath, passphrase: null, profileName: null, readOnly: false, cancellationToken);
        }

        var normalized = username?.Trim() ?? string.Empty;
        var profile = envelope.Profiles.FirstOrDefault(item =>
            string.Equals(item.Username, normalized, StringComparison.OrdinalIgnoreCase));
        var key = profile is null ? null : BookSecurityStore.UnlockEnvelope(envelope, normalized, password);
        if (key is null)
        {
            throw new InvalidBookPasswordException("That profile name or password is not correct.");
        }

        string passphrase;
        try
        {
            passphrase = BookSecurityStore.KeyToPassphrase(key);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
        }

        return await OpenCoreAsync(fullPath, passphrase, profile!.Username, readOnly: false, cancellationToken);
    }

    /// <summary>
    /// Opens an encrypted book with an already unwrapped passphrase. Used for
    /// verifying encrypted backups; callers never persist the passphrase.
    /// </summary>
    internal static Task<BookSession> OpenWithKeyAsync(
        string path,
        string passphrase,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = System.IO.Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The book file does not exist.", fullPath);
        }

        return OpenCoreAsync(fullPath, passphrase, profileName: null, readOnly: false, cancellationToken);
    }

    /// <summary>
    /// Opens an existing book read-only. No <c>.ledger.lock</c> is taken and no write
    /// pragma is run, so the book can be inspected while the desktop app has it open
    /// and locked. Disposal only closes this connection; any other session's lock is
    /// untouched.
    /// </summary>
    public static Task<BookSession> OpenReadOnlyAsync(
        string path,
        CancellationToken cancellationToken = default) =>
        OpenReadOnlyCoreAsync(path, username: null, password: null, cancellationToken);

    /// <summary>Opens a protected book read-only using profile credentials.</summary>
    public static Task<BookSession> OpenReadOnlyAsync(
        string path,
        string username,
        string password,
        CancellationToken cancellationToken = default) =>
        OpenReadOnlyCoreAsync(path, username, password, cancellationToken);

    private static async Task<BookSession> OpenReadOnlyCoreAsync(
        string path,
        string? username,
        string? password,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = System.IO.Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The book file does not exist.", fullPath);
        }

        string? passphrase = null;
        string? profileName = null;
        if (BookSecurityStore.IsProtected(fullPath))
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            {
                throw new BookPasswordRequiredException(
                    "This book is protected. Enter a profile name and password to open it.");
            }

            var envelope = await BookSecurityStore.ReadEnvelopeAsync(fullPath, cancellationToken);
            var normalized = username.Trim();
            var profile = envelope?.Profiles.FirstOrDefault(item =>
                string.Equals(item.Username, normalized, StringComparison.OrdinalIgnoreCase));
            var key = profile is null ? null : BookSecurityStore.UnlockEnvelope(envelope!, normalized, password);
            if (key is null)
            {
                throw new InvalidBookPasswordException("That profile name or password is not correct.");
            }

            try
            {
                passphrase = BookSecurityStore.KeyToPassphrase(key);
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
            }

            profileName = profile!.Username;
        }

        return await OpenCoreAsync(fullPath, passphrase, profileName, readOnly: true, cancellationToken);
    }

    /// <summary>
    /// Encrypts an open unencrypted book in place and writes the security
    /// sidecar. The same session stays usable afterwards.
    /// </summary>
    public async Task EnableEncryptionAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsEncrypted || BookSecurityStore.IsProtected(Path))
        {
            throw new InvalidOperationException("This book is already protected.");
        }

        var (key, envelope) = BookSecurityStore.CreateNew(username, password);
        var passphrase = BookSecurityStore.KeyToPassphrase(key);
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
        var pendingSidecar = BookSecurityStore.SidecarPath(Path) + ".pending";
        var rekeyed = false;
        try
        {
            await BookSecurityStore.WriteEnvelopeFileAsync(pendingSidecar, envelope, cancellationToken);
            await using (var command = Connection.CreateCommand())
            {
                command.CommandText = $"PRAGMA rekey = '{passphrase}';";
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            rekeyed = true;
            File.Move(pendingSidecar, BookSecurityStore.SidecarPath(Path), overwrite: false);
            _cipherPassphrase = passphrase;
            ProfileName = username.Trim();
        }
        catch
        {
            if (rekeyed)
            {
                try
                {
                    await using var rollback = Connection.CreateCommand();
                    rollback.CommandText = "PRAGMA rekey = '';";
                    await rollback.ExecuteNonQueryAsync(CancellationToken.None);
                }
                catch
                {
                    // Best effort; the original exception is the actionable one.
                }
            }

            throw;
        }
        finally
        {
            TryDelete(pendingSidecar);
        }
    }

    private static async Task<BookSession> OpenCoreAsync(
        string fullPath,
        string? passphrase,
        string? profileName,
        bool readOnly,
        CancellationToken cancellationToken)
    {
        var fileLock = readOnly ? null : new BookFileLock(fullPath);
        SqliteConnection? connection = null;
        try
        {
            connection = readOnly
                ? await SqliteConnectionFactory.OpenReadOnlyAsync(fullPath, passphrase, cancellationToken)
                : await SqliteConnectionFactory.OpenAsync(fullPath, passphrase, cancellationToken);

            var version = await MigrationRunner.ReadSchemaVersionAsync(connection, cancellationToken);
            if (version > MigrationRunner.CurrentVersion)
            {
                throw new BookVersionException(
                    $"The book file uses schema version {version}, but this version of The Book supports " +
                    $"up to version {MigrationRunner.CurrentVersion}. Update The Book to open it.");
            }

            if (readOnly)
            {
                if (version < MigrationRunner.CurrentVersion)
                {
                    throw new InvalidOperationException(
                        $"The book file uses schema version {version}, but this version of The Book requires " +
                        $"schema version {MigrationRunner.CurrentVersion}. Open it in The Book to upgrade it " +
                        "before using read-only access.");
                }

                var readOnlySettings = await LoadSettingsAsync(connection, cancellationToken);
                return new BookSession(
                    fullPath, readOnlySettings, connection, fileLock: null, passphrase, profileName);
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

            return new BookSession(fullPath, settings, connection, fileLock, passphrase, profileName);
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
                fileLock?.Dispose();
            }

            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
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
            _cipherPassphrase = null;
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
