using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class TrialBalanceTests : ReportTestBase
{
    [Fact]
    public async Task Trial_balance_opening_period_closing_signs_are_correct()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);
        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -50000),
                (sales, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 15),
                "Cash sale",
                null,
                (cash, -10000),
                (sales, 10000)));

        var report = await new TrialBalanceService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        var cashRow = report.Rows.Single(r => r.Code == "1000");
        Assert.False(cashRow.IsGroup);
        Assert.Equal(-50000, cashRow.OpeningMinor);
        Assert.Equal(10000, cashRow.DebitMinor);
        Assert.Equal(0, cashRow.CreditMinor);
        Assert.Equal(-60000, cashRow.ClosingMinor);
        Assert.True(report.Totals.IsBalanced);
        Assert.Equal(50000, report.Totals.OpeningDebitMinor);
        Assert.Equal(50000, report.Totals.OpeningCreditMinor);
        Assert.Equal(10000, report.Totals.DebitMinor);
        Assert.Equal(10000, report.Totals.CreditMinor);
        Assert.Equal(60000, report.Totals.ClosingDebitMinor);
        Assert.Equal(60000, report.Totals.ClosingCreditMinor);
    }

    [Fact]
    public async Task Opening_voucher_is_in_opening_column_on_books_start()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);
        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -50000),
                (sales, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 15),
                "Cash sale",
                null,
                (cash, -10000),
                (sales, 10000)));

        var report = await new TrialBalanceService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        var cashRow = report.Rows.Single(r => r.Code == "1000");
        Assert.Equal(-50000, cashRow.OpeningMinor);
        Assert.Equal(10000, cashRow.DebitMinor);
    }

    [Fact]
    public async Task Contra_balance_shows_on_opposite_side_and_group_rollup_nets_it()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var assets = NewAccount("1000", "Assets", AccountType.Asset, isGroup: true);
        var assetsId = await InsertAsync(session, assets);
        var cash = await InsertAsync(
            session,
            NewAccount("1100", "Cash", AccountType.Asset, parentId: assetsId));
        var accumulated = await InsertAsync(
            session,
            NewAccount("1590", "Accumulated Depreciation", AccountType.Asset, parentId: assetsId));
        var capital = await InsertAsync(
            session,
            NewAccount("3000", "Capital", AccountType.Equity));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -50000),
                (accumulated, 10000),
                (capital, 40000)));

        var report = await new TrialBalanceService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        var accumulatedRow = report.Rows.Single(r => r.Code == "1590");
        Assert.Equal(10000, accumulatedRow.OpeningMinor);
        Assert.Equal(10000, accumulatedRow.ClosingMinor);

        var assetsRow = report.Rows.Single(r => r.Code == "1000" && r.IsGroup);
        Assert.Equal(-40000, assetsRow.OpeningMinor);
        Assert.Equal(-40000, assetsRow.ClosingMinor);
        Assert.Equal(assetsId, assetsRow.AccountId);
        Assert.Equal(0, assetsRow.Level);
        Assert.Equal(1, report.Rows.Single(r => r.Code == "1100").Level);
    }

    [Fact]
    public async Task Inactive_account_with_balance_is_included()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var legacy = NewAccount("9999", "Legacy Asset", AccountType.Asset);
        var legacyId = await InsertAsync(session, legacy);
        var dormant = NewAccount("8888", "Dormant Asset", AccountType.Asset, isActive: false);
        await InsertAsync(session, dormant);

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -1000),
                (legacyId, 1000)));

        await new AccountRepository(session).DeactivateAsync(legacyId);

        var report = await new TrialBalanceService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        Assert.Contains(report.Rows, r => r.Code == "9999" && !r.IsGroup);
        Assert.DoesNotContain(report.Rows, r => r.Code == "8888");
        Assert.True(report.Totals.IsBalanced);
    }
}
