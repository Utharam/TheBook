using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class DashboardTests : ReportTestBase
{
    [Fact]
    public async Task Dashboard_reports_totals_trend_top_ledgers_ratios_and_recent_vouchers()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var payable = await InsertAsync(session, NewAccount("2000", "Accounts payable", AccountType.Liability));
        var capital = await InsertAsync(session, NewAccount("3000", "Capital", AccountType.Equity));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));
        var rent = await InsertAsync(session, NewAccount("5000", "Rent expense", AccountType.Expense));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -100000),
                (capital, 100000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 10),
                "April sale",
                null,
                (cash, -50000),
                (sales, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 5, 15),
                "May sale",
                null,
                (cash, -30000),
                (sales, 30000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 5, 20),
                "Rent on account",
                null,
                (rent, -12000),
                (payable, 12000)));

        var snapshot = await new DashboardService().BuildAsync(session, new DateOnly(2026, 5, 31));

        Assert.Equal(new DateOnly(2026, 5, 31), snapshot.AsOf);
        Assert.Equal(new DateOnly(2026, 1, 1), snapshot.PeriodStart);
        Assert.Equal(new DateOnly(2026, 5, 31), snapshot.PeriodEnd);
        Assert.True(snapshot.HasEntries);

        Assert.Equal(180000, snapshot.BalanceSheet.AssetsMinor);
        Assert.Equal(12000, snapshot.BalanceSheet.LiabilitiesMinor);
        Assert.Equal(168000, snapshot.BalanceSheet.EquityMinor);
        Assert.True(snapshot.BalanceSheet.IsBalanced);

        Assert.Equal(80000, snapshot.ProfitAndLoss.RevenueMinor);
        Assert.Equal(12000, snapshot.ProfitAndLoss.ExpensesMinor);
        Assert.Equal(68000, snapshot.ProfitAndLoss.NetProfitMinor);

        Assert.Equal(6, snapshot.MonthlyTrend.Count);
        Assert.Equal("Dec 2025", snapshot.MonthlyTrend[0].Label);
        Assert.Equal("May 2026", snapshot.MonthlyTrend[^1].Label);
        var april = snapshot.MonthlyTrend.Single(month => month.Label == "Apr 2026");
        Assert.Equal(50000, april.RevenueMinor);
        Assert.Equal(0, april.ExpensesMinor);
        Assert.Equal(50000, april.NetMinor);
        var may = snapshot.MonthlyTrend.Single(month => month.Label == "May 2026");
        Assert.Equal(30000, may.RevenueMinor);
        Assert.Equal(12000, may.ExpensesMinor);
        Assert.Equal(18000, may.NetMinor);

        Assert.Equal(5, snapshot.TopLedgers.Count);
        Assert.Equal("1000", snapshot.TopLedgers[0].Code);
        Assert.Equal(-180000, snapshot.TopLedgers[0].ClosingMinor);
        Assert.Equal("3000", snapshot.TopLedgers[1].Code);
        Assert.Equal(100000, snapshot.TopLedgers[1].ClosingMinor);
        Assert.Equal("4000", snapshot.TopLedgers[2].Code);
        Assert.All(snapshot.TopLedgers, ledger => Assert.NotEqual(0, ledger.ClosingMinor));

        Assert.Equal(85m, snapshot.Ratios.NetProfitPercent);
        Assert.Equal(12000m / 168000m, snapshot.Ratios.DebtToEquity);
        Assert.Equal(68000m / 168000m * 100m, snapshot.Ratios.ReturnOnEquityPercent);

        Assert.Equal(4, snapshot.RecentVouchers.Count);
        Assert.Equal(new DateOnly(2026, 5, 20), snapshot.RecentVouchers[0].Date);
        Assert.Equal("Rent on account", snapshot.RecentVouchers[0].Narration);
    }

    [Fact]
    public async Task Dashboard_of_an_empty_book_is_zeroed_and_reports_no_ratios()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var snapshot = await new DashboardService().BuildAsync(session, new DateOnly(2026, 5, 31));

        Assert.False(snapshot.HasEntries);
        Assert.Equal(0, snapshot.BalanceSheet.AssetsMinor);
        Assert.Equal(0, snapshot.BalanceSheet.LiabilitiesMinor);
        Assert.Equal(0, snapshot.BalanceSheet.EquityMinor);
        Assert.Equal(0, snapshot.ProfitAndLoss.RevenueMinor);
        Assert.Equal(0, snapshot.ProfitAndLoss.ExpensesMinor);
        Assert.Equal(0, snapshot.ProfitAndLoss.NetProfitMinor);
        Assert.Equal(6, snapshot.MonthlyTrend.Count);
        Assert.All(snapshot.MonthlyTrend, month =>
        {
            Assert.Equal(0, month.RevenueMinor);
            Assert.Equal(0, month.ExpensesMinor);
            Assert.Equal(0, month.NetMinor);
        });
        Assert.Empty(snapshot.TopLedgers);
        Assert.Empty(snapshot.RecentVouchers);
        Assert.Null(snapshot.Ratios.NetProfitPercent);
        Assert.Null(snapshot.Ratios.DebtToEquity);
        Assert.Null(snapshot.Ratios.ReturnOnEquityPercent);
    }

    [Fact]
    public async Task Dashboard_without_revenue_leaves_net_profit_percent_unavailable()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var capital = await InsertAsync(session, NewAccount("3000", "Capital", AccountType.Equity));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -100000),
                (capital, 100000)));

        var snapshot = await new DashboardService().BuildAsync(session, new DateOnly(2026, 5, 31));

        Assert.True(snapshot.HasEntries);
        Assert.Null(snapshot.Ratios.NetProfitPercent);
        Assert.Equal(0m, snapshot.Ratios.DebtToEquity);
        Assert.Equal(0m, snapshot.Ratios.ReturnOnEquityPercent);
        Assert.Single(snapshot.TopLedgers, ledger => ledger.Code == "1000");
    }

    [Fact]
    public async Task Dashboard_leaves_leverage_and_return_unavailable_when_equity_is_negative()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var capital = await InsertAsync(session, NewAccount("3000", "Capital", AccountType.Equity));
        var expense = await InsertAsync(session, NewAccount("5000", "Loss expense", AccountType.Expense));
        var payable = await InsertAsync(session, NewAccount("2000", "Payable", AccountType.Liability));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -10000),
                (capital, 10000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 5, 10),
                "Loss on credit",
                null,
                (expense, -20000),
                (payable, 20000)));

        var snapshot = await new DashboardService().BuildAsync(session, new DateOnly(2026, 5, 31));

        Assert.Equal(-10000, snapshot.BalanceSheet.EquityMinor);
        Assert.Null(snapshot.Ratios.NetProfitPercent);
        Assert.Null(snapshot.Ratios.DebtToEquity);
        Assert.Null(snapshot.Ratios.ReturnOnEquityPercent);
    }

    [Fact]
    public async Task Dashboard_groups_foreign_currency_activity_by_currency()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { FxEnabled = true });

        var posted = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 5),
            "EUR sale",
            "FX-1",
            [
                new VoucherLineDraft(cash, -110000, null, "EUR", "1.10", -100000, 2),
                new VoucherLineDraft(sales, 110000, null),
            ]));
        Assert.True(posted.Success, string.Join(" ", posted.Errors));

        var snapshot = await new DashboardService().BuildAsync(session, new DateOnly(2026, 5, 31));

        var eur = Assert.Single(snapshot.ForexCurrencies!);
        Assert.Equal("EUR", eur.Code);
        Assert.Equal("Euro", eur.Name);
        Assert.Equal(2, eur.DecimalPlaces);
        Assert.Equal(-1000m, eur.ForeignNet);
        Assert.Equal(-110000, eur.BaseNetMinor);
        Assert.Equal(1, eur.LineCount);
    }
}
