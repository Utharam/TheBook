using System.Globalization;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class ProfitAndLossTests : ReportTestBase
{
    [Fact]
    public async Task Profit_and_loss_reports_natural_amounts_and_net_profit()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));
        var rent = await InsertAsync(session, NewAccount("5000", "Rent expense", AccountType.Expense));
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
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 10),
                "Cash sale",
                null,
                (cash, -50000),
                (sales, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 12),
                "Rent",
                null,
                (rent, -15000),
                (cash, 15000)));

        var report = await new ProfitAndLossService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        Assert.Equal(2, report.Rows.Count);

        var salesRow = Assert.Single(report.Rows, row => row.Type == AccountType.Revenue);
        Assert.Equal("4000", salesRow.Code);
        Assert.Equal("Sales", salesRow.Name);
        Assert.False(salesRow.IsGroup);
        Assert.Equal(0, salesRow.Level);
        Assert.Equal(50000, salesRow.AmountMinor);

        var rentRow = Assert.Single(report.Rows, row => row.Type == AccountType.Expense);
        Assert.Equal("5000", rentRow.Code);
        Assert.False(rentRow.IsGroup);
        Assert.Equal(0, rentRow.Level);
        Assert.Equal(15000, rentRow.AmountMinor);

        Assert.Equal(50000, report.Totals.RevenueMinor);
        Assert.Equal(15000, report.Totals.ExpensesMinor);
        Assert.Equal(35000, report.Totals.NetProfitMinor);
    }

    [Fact]
    public async Task Profit_and_loss_net_profit_is_negative_for_a_loss()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));
        var rent = await InsertAsync(session, NewAccount("5000", "Rent expense", AccountType.Expense));

        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 10),
                "Cash sale",
                null,
                (cash, -10000),
                (sales, 10000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 12),
                "Rent",
                null,
                (rent, -25000),
                (cash, 25000)));

        var report = await new ProfitAndLossService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        Assert.Equal(10000, report.Totals.RevenueMinor);
        Assert.Equal(25000, report.Totals.ExpensesMinor);
        Assert.Equal(-15000, report.Totals.NetProfitMinor);
    }

    [Fact]
    public async Task Profit_and_loss_rolls_up_groups_without_double_counting()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));

        var revenueGroupId = await InsertAsync(
            session,
            NewAccount("4000", "Revenue", AccountType.Revenue, isGroup: true));
        var sales = await InsertAsync(
            session,
            NewAccount("4100", "Sales", AccountType.Revenue, parentId: revenueGroupId));
        var discounts = await InsertAsync(
            session,
            NewAccount("4900", "Discounts", AccountType.Revenue, parentId: revenueGroupId));

        var expenseGroupId = await InsertAsync(
            session,
            NewAccount("5000", "Expenses", AccountType.Expense, isGroup: true));
        var rent = await InsertAsync(
            session,
            NewAccount("5100", "Rent", AccountType.Expense, parentId: expenseGroupId));
        var utilities = await InsertAsync(
            session,
            NewAccount("5200", "Utilities", AccountType.Expense, parentId: expenseGroupId));

        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 10),
                "Sale with discount",
                null,
                (cash, -80000),
                (sales, 100000),
                (discounts, -20000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 12),
                "Running costs",
                null,
                (rent, -15000),
                (utilities, -5000),
                (cash, 20000)));

        var report = await new ProfitAndLossService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        Assert.Equal(6, report.Rows.Count);

        var revenueGroup = report.Rows.Single(row => row.Code == "4000");
        Assert.True(revenueGroup.IsGroup);
        Assert.Equal(0, revenueGroup.Level);
        Assert.Equal(80000, revenueGroup.AmountMinor);

        var salesRow = report.Rows.Single(row => row.Code == "4100");
        Assert.False(salesRow.IsGroup);
        Assert.Equal(1, salesRow.Level);
        Assert.Equal(100000, salesRow.AmountMinor);

        var discountsRow = report.Rows.Single(row => row.Code == "4900");
        Assert.Equal(1, discountsRow.Level);
        Assert.Equal(-20000, discountsRow.AmountMinor);

        var expenseGroup = report.Rows.Single(row => row.Code == "5000");
        Assert.True(expenseGroup.IsGroup);
        Assert.Equal(0, expenseGroup.Level);
        Assert.Equal(20000, expenseGroup.AmountMinor);

        Assert.Equal(80000, report.Totals.RevenueMinor);
        Assert.Equal(20000, report.Totals.ExpensesMinor);
        Assert.Equal(60000, report.Totals.NetProfitMinor);

        var tree = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            report.Rows,
            session.Settings,
            [],
            CultureInfo.InvariantCulture);
        Assert.Equal(2, tree.Roots.Count);
        Assert.Equal("4000 Revenue", tree.Roots[0].Cells[0]);
        Assert.Equal("800.00", tree.Roots[0].Cells[1]);
        Assert.Equal(2, tree.Roots[0].Children?.Count);
    }

    [Fact]
    public async Task Profit_and_loss_window_is_inclusive_and_excludes_outside_dates()
    {
        var settings = new BookSettings("Test Books", "USD", 2, 1, new DateOnly(2026, 1, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));

        await PostAsync(session, CashSale(cash, sales, new DateOnly(2026, 1, 15), 1000));
        await PostAsync(session, CashSale(cash, sales, new DateOnly(2026, 4, 1), 2000));
        await PostAsync(session, CashSale(cash, sales, new DateOnly(2026, 4, 30), 3000));
        await PostAsync(session, CashSale(cash, sales, new DateOnly(2026, 5, 1), 4000));

        var report = await new ProfitAndLossService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        var salesRow = Assert.Single(report.Rows);
        Assert.Equal(5000, salesRow.AmountMinor);
        Assert.Equal(5000, report.Totals.RevenueMinor);
    }

    [Fact]
    public async Task Profit_and_loss_includes_inactive_accounts_with_activity()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var salesId = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));

        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 10),
                "Cash sale",
                null,
                (cash, -50000),
                (salesId, 50000)));

        await new AccountRepository(session).DeactivateAsync(salesId);

        var report = await new ProfitAndLossService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        var salesRow = Assert.Single(report.Rows);
        Assert.Equal("4000", salesRow.Code);
        Assert.Equal(50000, salesRow.AmountMinor);
    }

    private static VoucherDraft CashSale(Guid cash, Guid sales, DateOnly date, long amount) =>
        Draft(
            VoucherType.Journal,
            date,
            "Cash sale",
            null,
            (cash, -amount),
            (sales, amount));
}
