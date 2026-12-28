using System.Text.Json;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Agent.Tests;

/// <summary>
/// Shared fixture for agent and MCP tests: temporary book files and one seeded
/// book with an April fiscal year, opening balances, April activity, and one
/// May entry so default date windows can be distinguished from wider ranges.
/// </summary>
public abstract class ToolTestBase : IDisposable
{
    private readonly List<string> _directories = [];

    protected static DateOnly FixedToday => new(2026, 4, 30);

    protected string TempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "thebook-agent-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return directory;
    }

    protected string TempBook(string name = "book.ledger") =>
        Path.Combine(TempDirectory(), name);

    protected static BookSettings Settings() =>
        new("Test Books", "INR", 2, 4, new DateOnly(2026, 4, 1));

    protected sealed record SeededBook(
        string Path,
        Guid CashId,
        Guid SalesId,
        Guid CapitalId,
        Guid RentId,
        Guid IncomeGroupId,
        Guid InactiveId);

    protected async Task<SeededBook> CreateSeededBookAsync(string path)
    {
        await using var session = await BookSession.CreateAsync(path, Settings());
        return await SeedAsync(session);
    }

    protected static async Task<SeededBook> SeedAsync(BookSession session)
    {
        var accounts = new AccountRepository(session);
        var cash = await accounts.InsertAsync(NewAccount("1000", "Cash", AccountType.Asset));
        var capital = await accounts.InsertAsync(NewAccount("3000", "Capital", AccountType.Equity));
        var income = await accounts.InsertAsync(
            NewAccount("4", "Income", AccountType.Revenue, isGroup: true));
        var sales = await accounts.InsertAsync(
            NewAccount("4000", "Sales", AccountType.Revenue, parentId: income.Id));
        var rent = await accounts.InsertAsync(NewAccount("5000", "Rent", AccountType.Expense));
        var inactive = await accounts.InsertAsync(
            NewAccount("6000", "Old Sales", AccountType.Revenue, isActive: false));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash.Id, -50000),
                (capital.Id, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 15),
                "Cash sale",
                "INV-1",
                (cash.Id, -10000),
                (sales.Id, 10000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Receipt,
                new DateOnly(2026, 4, 20),
                "Customer payment",
                "RCPT-2",
                (cash.Id, -3000),
                (sales.Id, 3000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Payment,
                new DateOnly(2026, 5, 2),
                "Rent",
                "RENT-1",
                (rent.Id, -1000),
                (cash.Id, 1000)));

        return new SeededBook(
            session.Path,
            cash.Id,
            sales.Id,
            capital.Id,
            rent.Id,
            income.Id,
            inactive.Id);
    }

    protected static Account NewAccount(
        string code,
        string name,
        AccountType type,
        bool isGroup = false,
        Guid? parentId = null,
        bool isActive = true) =>
        new(Guid.NewGuid(), parentId, code, name, type, isGroup, isActive, null);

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

    protected static JsonElement Args(string json = "{}")
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    protected static async Task<(ToolResult Result, JsonElement Json)> CallAsync(
        BookToolHost host,
        string tool,
        string argsJson = "{}")
    {
        var result = await host.ExecuteAsync(tool, Args(argsJson));
        using var document = JsonDocument.Parse(result.Text);
        return (result, document.RootElement.Clone());
    }

    protected static string ErrorText(JsonElement json) =>
        json.GetProperty("error").GetString() ?? string.Empty;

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
