using System.Data;
using System.Globalization;
using Dapper;
using TheBook.Core;

namespace TheBook.Data;

/// <summary>
/// Reads and updates the single book record. Identity (name and legal name)
/// stays editable forever; the currency, decimal places, fiscal-year start,
/// and books start date may change only while the book has no vouchers.
/// </summary>
public sealed class BookRepository(BookSession session)
{
    public async Task<bool> HasAnyVoucherAsync(CancellationToken cancellationToken = default) =>
        await session.Connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                "SELECT COUNT(*) FROM vouchers;",
                cancellationToken: cancellationToken)) > 0;

    public async Task<string?> GetLegalNameAsync(CancellationToken cancellationToken = default) =>
        await session.Connection.ExecuteScalarAsync<string?>(
            new CommandDefinition(
                "SELECT legal_name FROM book LIMIT 1;",
                cancellationToken: cancellationToken));

    /// <summary>Renames the book; both values may stay as they are by passing the current ones.</summary>
    public async Task UpdateNameAsync(
        string name,
        string? legalName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var affected = await session.Connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE book SET name = @name, legal_name = @legalName;",
                new
                {
                    name,
                    legalName = string.IsNullOrWhiteSpace(legalName) ? null : legalName.Trim(),
                },
                cancellationToken: cancellationToken));

        ThrowIfMissing(affected);
    }

    /// <summary>
    /// Replaces the core book properties. The update is refused inside a write
    /// transaction once any voucher exists, so no voucher can ever sit outside
    /// the currency, scale, or fiscal year it was posted under.
    /// </summary>
    public async Task UpdateCoreAsync(
        BookSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            var voucherCount = await session.Connection.ExecuteScalarAsync<long>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM vouchers;",
                    transaction: tx,
                    cancellationToken: cancellationToken));
            if (voucherCount > 0)
            {
                throw new InvalidOperationException(
                    "The currency, decimal places, fiscal year start, and books start date " +
                    "are locked after the first voucher. The book name and legal name remain editable.");
            }

            var affected = await session.Connection.ExecuteAsync(
                new CommandDefinition(
                    """
                    UPDATE book
                    SET base_currency = @currency,
                        decimal_places = @decimalPlaces,
                        fiscal_year_start_month = @fiscalYearStartMonth,
                        books_start_date = @booksStartDate;
                    """,
                    new
                    {
                        currency = settings.Currency,
                        decimalPlaces = settings.DecimalPlaces,
                        fiscalYearStartMonth = settings.FiscalYearStartMonth,
                        booksStartDate = settings.BooksStartDate.ToString(
                            "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    },
                    tx,
                    cancellationToken: cancellationToken));

            ThrowIfMissing(affected);
            await tx.CommitAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; nothing to undo.
            }

            throw;
        }
    }

    private static void ThrowIfMissing(int affected)
    {
        if (affected == 0)
        {
            throw new InvalidOperationException("The book record is missing.");
        }
    }
}
