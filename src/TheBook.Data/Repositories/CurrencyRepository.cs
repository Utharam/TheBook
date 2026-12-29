using System.Globalization;
using Dapper;
using TheBook.Core;

namespace TheBook.Data;

/// <summary>Result of creating or updating a currency master entry.</summary>
public sealed record CurrencySaveResult(bool Success, CurrencyInfo? Value, IReadOnlyList<string> Errors)
{
    public static CurrencySaveResult Ok(CurrencyInfo value) => new(true, value, []);

    public static CurrencySaveResult Fail(params string[] errors) => new(false, null, errors);

    public static CurrencySaveResult Fail(IReadOnlyList<string> errors) => new(false, null, errors);
}

/// <summary>
/// Per-book currency master. Defaults are seeded by the v6 migration and by new
/// book creation; custom currencies can be added and any non-base currency can
/// be enabled or disabled. The book's base currency is always kept enabled.
/// </summary>
public sealed class CurrencyRepository(BookSession session)
{
    public async Task<IReadOnlyList<CurrencyInfo>> GetCurrenciesAsync(
        bool includeDisabled = false,
        CancellationToken cancellationToken = default)
    {
        var rows = await session.Connection.QueryAsync<CurrencyRow>(
            new CommandDefinition(
                """
                SELECT code, name, decimal_places, is_enabled, is_default
                FROM currencies
                WHERE @includeDisabled = 1 OR is_enabled = 1
                ORDER BY is_default DESC, code COLLATE NOCASE;
                """,
                new { includeDisabled = includeDisabled ? 1 : 0 },
                cancellationToken: cancellationToken));

        var baseCode = session.Settings.Currency;
        return rows.Select(row => row.ToInfo(baseCode)).ToList();
    }

    public Task<IReadOnlyList<CurrencyInfo>> GetEnabledCurrenciesAsync(
        CancellationToken cancellationToken = default) =>
        GetCurrenciesAsync(includeDisabled: false, cancellationToken);

    public async Task<CurrencyInfo?> GetCurrencyAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = CurrencyCatalog.NormalizeCode(code);
        if (normalized is null)
        {
            return null;
        }

        var row = await session.Connection.QuerySingleOrDefaultAsync<CurrencyRow>(
            new CommandDefinition(
                """
                SELECT code, name, decimal_places, is_enabled, is_default
                FROM currencies
                WHERE code COLLATE NOCASE = @code;
                """,
                new { code = normalized },
                cancellationToken: cancellationToken));

        return row?.ToInfo(session.Settings.Currency);
    }

    /// <summary>Inserts a currency or updates its name/decimals/enabled flag.</summary>
    public async Task<CurrencySaveResult> SaveCurrencyAsync(
        CurrencyInfo currency,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(currency);

        var code = CurrencyCatalog.NormalizeCode(currency.Code);
        if (code is null)
        {
            return CurrencySaveResult.Fail("Currency code must be three letters, for example USD.");
        }

        var name = currency.Name.Trim();
        if (name.Length == 0)
        {
            return CurrencySaveResult.Fail("Enter a currency name.");
        }

        if (currency.DecimalPlaces is < 0 or > 4)
        {
            return CurrencySaveResult.Fail("Decimal places must be a whole number between 0 and 4.");
        }

        var existing = await GetCurrencyAsync(code, cancellationToken);
        var isBase = string.Equals(code, session.Settings.Currency, StringComparison.OrdinalIgnoreCase);
        var catalog = CurrencyCatalog.FindDefault(code);
        var isDefault = existing?.IsDefault ?? catalog is not null;
        var enabled = isBase || existing?.IsEnabled == true || currency.IsEnabled;

        var now = Timestamp();
        await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO currencies (
                    code, name, decimal_places, is_enabled, is_default, created_at, updated_at)
                VALUES (@code, @name, @decimals, @enabled, @isDefault, @now, @now)
                ON CONFLICT(code) DO UPDATE SET
                    name = excluded.name,
                    decimal_places = excluded.decimal_places,
                    is_enabled = excluded.is_enabled,
                    updated_at = excluded.updated_at;
                """,
                new
                {
                    code,
                    name,
                    decimals = currency.DecimalPlaces,
                    enabled = enabled ? 1 : 0,
                    isDefault = isDefault ? 1 : 0,
                    now,
                },
                cancellationToken: cancellationToken));

        return CurrencySaveResult.Ok(new CurrencyInfo(code, name, currency.DecimalPlaces, enabled, isDefault));
    }

    /// <summary>Enables or disables a non-base currency. Disabling hides it from FX entry only.</summary>
    public async Task<CurrencySaveResult> SetEnabledAsync(
        string code,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        var existing = await GetCurrencyAsync(code, cancellationToken);
        if (existing is null)
        {
            return CurrencySaveResult.Fail($"Currency '{code}' does not exist.");
        }

        if (!enabled && string.Equals(existing.Code, session.Settings.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return CurrencySaveResult.Fail(
                $"The book's base currency ({session.Settings.Currency}) must stay enabled.");
        }

        await session.Connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE currencies
                SET is_enabled = @enabled, updated_at = @now
                WHERE code COLLATE NOCASE = @code;
                """,
                new { enabled = enabled ? 1 : 0, now = Timestamp(), code = existing.Code },
                cancellationToken: cancellationToken));

        return CurrencySaveResult.Ok(existing with { IsEnabled = enabled });
    }

    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    private sealed record CurrencyRow(
        string code,
        string name,
        long decimal_places,
        long is_enabled,
        long is_default)
    {
        public CurrencyInfo ToInfo(string baseCurrency) => new(
            code.ToUpperInvariant(),
            name,
            (int)decimal_places,
            string.Equals(code, baseCurrency, StringComparison.OrdinalIgnoreCase) || is_enabled == 1,
            is_default == 1);
    }
}
