using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TheBook.Data;

/// <summary>
/// One login profile in the unencrypted security sidecar. The password is never
/// stored; only a salt and the book key wrapped with a password-derived key.
/// </summary>
public sealed record BookSecurityProfile(
    string Username,
    string Role,
    string Kdf,
    int Iterations,
    string Salt,
    string Nonce,
    string Ciphertext,
    string Tag,
    string CreatedAt);

/// <summary>The JSON envelope stored beside a protected book as &lt;book&gt;.auth.</summary>
public sealed record BookSecurityEnvelope(int Version, IReadOnlyList<BookSecurityProfile> Profiles);

/// <summary>
/// Password-based envelope encryption for book files. Each book gets a random
/// 256-bit data key; every profile stores its own salt, KDF parameters and an
/// AES-256-GCM wrapped copy of that key. Passwords and unwrapped keys are never
/// written to disk. Losing every profile password means the book cannot be
/// recovered — there is no backdoor or recovery key.
/// </summary>
public static class BookSecurityStore
{
    public const string SidecarSuffix = ".auth";
    public const string DefaultAdminUsername = "admin";
    public const string AdminRole = "Admin";
    public const string UserRole = "User";
    public const string KdfName = "PBKDF2-HMAC-SHA512";
    public const int CurrentVersion = 1;
    public const int DefaultIterations = 210_000;
    public const int MinimumPasswordLength = 8;
    public const int MaximumUsernameLength = 64;

    private const int KeySizeBytes = 32;
    private const int SaltSizeBytes = 16;
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;
    private static readonly byte[] AssociatedData = Encoding.UTF8.GetBytes("TheBook.BookKey.v1");

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>The sidecar path for a book, or null when the path is blank.</summary>
    public static string SidecarPath(string bookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookPath);
        return Path.GetFullPath(bookPath) + SidecarSuffix;
    }

    /// <summary>True when the book has a security envelope beside it.</summary>
    public static bool IsProtected(string bookPath) =>
        !string.IsNullOrWhiteSpace(bookPath) && File.Exists(SidecarPath(bookPath));

    /// <summary>Reads the sidecar, or null when the book has no security envelope.</summary>
    public static async Task<BookSecurityEnvelope?> ReadEnvelopeAsync(
        string bookPath,
        CancellationToken cancellationToken = default)
    {
        var path = SidecarPath(bookPath);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var envelope = await JsonSerializer.DeserializeAsync<BookSecurityEnvelope>(
                stream,
                SerializerOptions,
                cancellationToken);
            if (envelope is null ||
                envelope.Version != CurrentVersion ||
                envelope.Profiles is null ||
                envelope.Profiles.Count == 0)
            {
                throw new InvalidDataException(
                    "The book security profile is unreadable or uses an unsupported format.");
            }

            return envelope;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The book security profile is unreadable or uses an unsupported format.",
                exception);
        }
    }

    /// <summary>Returns the first profile name for login prefilling, when present.</summary>
    public static async Task<string?> GetFirstUsernameAsync(
        string bookPath,
        CancellationToken cancellationToken = default)
    {
        var envelope = await ReadEnvelopeAsync(bookPath, cancellationToken);
        return envelope?.Profiles.FirstOrDefault()?.Username;
    }

    /// <summary>Builds a fresh envelope with one admin profile and its random book key.</summary>
    public static (byte[] Key, BookSecurityEnvelope Envelope) CreateNew(
        string username,
        string password,
        string role = AdminRole,
        int iterations = DefaultIterations)
    {
        var key = RandomNumberGenerator.GetBytes(KeySizeBytes);
        var profile = CreateProfile(username, password, key, role, iterations);
        return (key, new BookSecurityEnvelope(CurrentVersion, [profile]));
    }

    /// <summary>Creates a sidecar with one profile (does not touch the book file).</summary>
    public static async Task<BookSecurityEnvelope> CreateAsync(
        string bookPath,
        string username,
        string password,
        string role = AdminRole,
        int iterations = DefaultIterations,
        CancellationToken cancellationToken = default)
    {
        if (File.Exists(SidecarPath(bookPath)))
        {
            throw new InvalidOperationException("This book already has a security profile.");
        }

        var (_, envelope) = CreateNew(username, password, role, iterations);
        await WriteEnvelopeAsync(bookPath, envelope, cancellationToken);
        return envelope;
    }

    /// <summary>
    /// Adds another profile by unwrapping the book key with an existing profile
    /// and wrapping the same key with the new profile's password.
    /// </summary>
    public static async Task<BookSecurityEnvelope> AddProfileAsync(
        string bookPath,
        string existingUsername,
        string existingPassword,
        string newUsername,
        string newPassword,
        string role = UserRole,
        int iterations = DefaultIterations,
        CancellationToken cancellationToken = default)
    {
        var envelope = await ReadEnvelopeAsync(bookPath, cancellationToken)
            ?? throw new InvalidOperationException("This book is not protected.");
        var key = UnlockEnvelope(envelope, existingUsername, existingPassword)
            ?? throw new Exceptions.InvalidBookPasswordException("That username or password is not correct.");
        try
        {
            var normalized = NormalizeUsername(newUsername);
            if (envelope.Profiles.Any(item =>
                    string.Equals(item.Username, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("A profile with that name already exists.", nameof(newUsername));
            }

            var profile = CreateProfile(normalized, newPassword, key, role, iterations);
            var updated = envelope with { Profiles = [.. envelope.Profiles, profile] };
            await WriteEnvelopeAsync(bookPath, updated, cancellationToken);
            return updated;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Unwraps the book key for a profile, or returns null when the profile or
    /// password is wrong. The caller owns and should clear the returned array.
    /// </summary>
    public static async Task<byte[]?> UnlockAsync(
        string bookPath,
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var envelope = await ReadEnvelopeAsync(bookPath, cancellationToken);
        return envelope is null ? null : UnlockEnvelope(envelope, username, password);
    }

    /// <summary>Unwraps the book key from an already loaded envelope.</summary>
    public static byte[]? UnlockEnvelope(
        BookSecurityEnvelope envelope,
        string username,
        string password)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var normalized = username.Trim();
        var profile = envelope.Profiles.FirstOrDefault(item =>
            string.Equals(item.Username, normalized, StringComparison.OrdinalIgnoreCase));
        if (profile is null || !string.Equals(profile.Kdf, KdfName, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var salt = Convert.FromBase64String(profile.Salt);
            var nonce = Convert.FromBase64String(profile.Nonce);
            var ciphertext = Convert.FromBase64String(profile.Ciphertext);
            var tag = Convert.FromBase64String(profile.Tag);
            if (salt.Length < 8 || nonce.Length != NonceSizeBytes ||
                ciphertext.Length != KeySizeBytes || tag.Length != TagSizeBytes ||
                profile.Iterations < 1)
            {
                return null;
            }

            var kek = DeriveKek(password, salt, profile.Iterations);
            var key = new byte[KeySizeBytes];
            try
            {
                using var aes = new AesGcm(kek, TagSizeBytes);
                aes.Decrypt(nonce, ciphertext, tag, key, AssociatedData);
                return key;
            }
            catch (CryptographicException)
            {
                CryptographicOperations.ZeroMemory(key);
                return null;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(kek);
            }
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Converts an unwrapped 256-bit key to the SQLCipher passphrase.</summary>
    public static string KeyToPassphrase(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeySizeBytes)
        {
            throw new ArgumentException("The book key must be 32 bytes.", nameof(key));
        }

        return Convert.ToHexString(key);
    }

    /// <summary>Parses a passphrase produced by <see cref="KeyToPassphrase"/>.</summary>
    public static byte[] PassphraseToKey(string passphrase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passphrase);
        return Convert.FromHexString(passphrase);
    }

    /// <summary>Atomically writes the JSON security envelope beside the book.</summary>
    public static async Task WriteEnvelopeAsync(
        string bookPath,
        BookSecurityEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var path = SidecarPath(bookPath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, envelope, SerializerOptions, cancellationToken);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>Writes an envelope to an explicit temporary path for staged rekeying.</summary>
    public static async Task WriteEnvelopeFileAsync(
        string path,
        BookSecurityEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(envelope);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, envelope, SerializerOptions, cancellationToken);
    }

    private static BookSecurityProfile CreateProfile(
        string username,
        string password,
        byte[] bookKey,
        string role,
        int iterations)
    {
        var normalized = NormalizeUsername(username);
        ValidatePassword(password);
        if (iterations < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
        var kek = DeriveKek(password, salt, iterations);
        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var ciphertext = new byte[bookKey.Length];
        var tag = new byte[TagSizeBytes];
        try
        {
            using var aes = new AesGcm(kek, TagSizeBytes);
            aes.Encrypt(nonce, bookKey, ciphertext, tag, AssociatedData);
            return new BookSecurityProfile(
                normalized,
                string.IsNullOrWhiteSpace(role) ? UserRole : role.Trim(),
                KdfName,
                iterations,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(ciphertext),
                Convert.ToBase64String(tag),
                DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    private static string NormalizeUsername(string username)
    {
        var trimmed = username?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("A profile name is required.", nameof(username));
        }

        if (trimmed.Length > MaximumUsernameLength)
        {
            throw new ArgumentException(
                $"A profile name can be at most {MaximumUsernameLength} characters.",
                nameof(username));
        }

        return trimmed;
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinimumPasswordLength)
        {
            throw new ArgumentException(
                $"A password must be at least {MinimumPasswordLength} characters.",
                nameof(password));
        }
    }

    private static byte[] DeriveKek(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA512,
            KeySizeBytes);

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
}
