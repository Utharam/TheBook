using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

/// <summary>
/// Shared fixtures for report tests: a book whose books start date is 2026-04-01,
/// with helpers for seeding accounts and posting vouchers through the real posting path.
/// </summary>
public abstract class ReportTestBase : IDisposable
{
    private readonly List<string> _directories = [];

    protected string TempBook()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "thebook-reports-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return Path.Combine(directory, "book.ledger");
    }

    protected static BookSettings Settings() =>
        new("Test Books", "USD", 2, 1, new DateOnly(2026, 4, 1));

    protected static Account NewAccount(
        string code,
        string name,
        AccountType type,
        bool isGroup = false,
        Guid? parentId = null,
        bool isActive = true) =>
        new(Guid.NewGuid(), parentId, code, name, type, isGroup, isActive, null);

    protected static async Task<Guid> InsertAsync(BookSession session, Account account) =>
        (await new AccountRepository(session).InsertAsync(account)).Id;

    protected static async Task<(Guid CashId, Guid SalesId)> SeedCashAndSalesAsync(BookSession session)
    {
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));
        return (cash, sales);
    }

    protected static VoucherDraft Draft(
        VoucherType type,
        DateOnly date,
        string? narration,
        string? reference,
        params (Guid AccountId, long AmountMinor)[] lines) =>
        new(
            type,
            date,
            narration,
            reference,
            lines.Select(line => new VoucherLineDraft(line.AccountId, line.AmountMinor, null)).ToList());

    protected static async Task PostAsync(BookSession session, VoucherDraft draft)
    {
        var result = await new PostingService(session).PostManualAsync(draft);
        Assert.True(result.Success, string.Join(" ", result.Errors));
    }

    protected static async Task PostOpeningAsync(BookSession session, VoucherDraft draft)
    {
        var result = await new PostingService(session).PostOpeningAsync(draft);
        Assert.True(result.Success, string.Join(" ", result.Errors));
    }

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
