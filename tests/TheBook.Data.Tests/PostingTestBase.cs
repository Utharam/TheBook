using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

/// <summary>
/// Shared fixtures for posting tests: a book whose fiscal year 2026 starts on 2026-04-01,
/// seeded with one asset and one revenue account.
/// </summary>
public abstract class PostingTestBase : BookTest
{
    protected Guid CashId { get; private set; }

    protected Guid SalesId { get; private set; }

    protected static new BookSettings Settings() =>
        new("Test Books", "USD", 2, 1, new DateOnly(2026, 4, 1));

    protected async Task SeedCashAndSales(BookSession session)
    {
        var repository = new AccountRepository(session);
        CashId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        SalesId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;
    }

    protected VoucherDraft Draft(long cashAmount, long salesAmount, DateOnly date) =>
        new(VoucherType.Journal, date, "Test voucher", null,
        [
            new VoucherLineDraft(CashId, cashAmount, null),
            new VoucherLineDraft(SalesId, salesAmount, null),
        ]);

    protected VoucherDraft OpeningDraft(long cashAmount, long salesAmount) =>
        new(VoucherType.Opening, new DateOnly(2026, 3, 31), "Opening balances", null,
        [
            new VoucherLineDraft(CashId, cashAmount, null),
            new VoucherLineDraft(SalesId, salesAmount, null),
        ]);
}
