using System.Globalization;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class BalanceSheetTests : ReportTestBase
{
    [Fact]
    public async Task Balance_sheet_reports_natural_amounts_and_is_balanced()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var assetsId = await InsertAsync(
            session,
            NewAccount("1000", "Assets", AccountType.Asset, isGroup: true));
        var cash = await InsertAsync(
            session,
            NewAccount("1100", "Cash", AccountType.Asset, parentId: assetsId));
        var accumulated = await InsertAsync(
            session,
            NewAccount("1590", "Accumulated depreciation", AccountType.Asset, parentId: assetsId));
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
                (cash, -110000),
                (accumulated, 10000),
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
                "Rent on account",
                null,
                (rent, -15000),
                (payable, 15000)));

        var report = await new BalanceSheetService().BuildAsync(
            session,
            new DateOnly(2026, 4, 30));

        Assert.DoesNotContain(report.Rows, row => row.Type is AccountType.Revenue or AccountType.Expense);

        var assetSection = Assert.Single(
            report.Rows,
            row => row.Section == BalanceSheetSection.Assets && row.Level == 0);
        Assert.True(assetSection.IsGroup);
        Assert.True(assetSection.IsSynthetic);
        Assert.Equal("Assets", assetSection.Name);
        Assert.Equal(150000, assetSection.AmountMinor);

        var assetGroup = report.Rows.Single(row => row.Code == "1000");
        Assert.True(assetGroup.IsGroup);
        Assert.Equal(1, assetGroup.Level);
        Assert.Equal(150000, assetGroup.AmountMinor);

        var cashRow = report.Rows.Single(row => row.Code == "1100");
        Assert.False(cashRow.IsGroup);
        Assert.Equal(2, cashRow.Level);
        Assert.Equal(160000, cashRow.AmountMinor);

        var accumulatedRow = report.Rows.Single(row => row.Code == "1590");
        Assert.Equal(2, accumulatedRow.Level);
        Assert.Equal(-10000, accumulatedRow.AmountMinor);

        var liabilitySection = Assert.Single(
            report.Rows,
            row => row.Section == BalanceSheetSection.Liabilities && row.Level == 0);
        Assert.Equal("Liabilities", liabilitySection.Name);
        Assert.Equal(15000, liabilitySection.AmountMinor);

        var payableRow = report.Rows.Single(row => row.Code == "2000");
        Assert.False(payableRow.IsGroup);
        Assert.Equal(1, payableRow.Level);
        Assert.Equal(15000, payableRow.AmountMinor);

        var equitySection = Assert.Single(
            report.Rows,
            row => row.Section == BalanceSheetSection.Equity && row.Level == 0);
        Assert.Equal("Equity", equitySection.Name);
        Assert.Equal(135000, equitySection.AmountMinor);

        var capitalRow = report.Rows.Single(row => row.Code == "3000");
        Assert.Equal(1, capitalRow.Level);
        Assert.Equal(100000, capitalRow.AmountMinor);

        var priorEarnings = report.Rows.Single(row => row.Name == "Retained earnings (prior years)");
        Assert.True(priorEarnings.IsSynthetic);
        Assert.Equal(BalanceSheetSection.Equity, priorEarnings.Section);
        Assert.Equal(1, priorEarnings.Level);
        Assert.Equal(0, priorEarnings.AmountMinor);

        var currentEarnings = report.Rows.Single(row => row.Name == "Current year earnings");
        Assert.True(currentEarnings.IsSynthetic);
        Assert.Equal(BalanceSheetSection.Equity, currentEarnings.Section);
        Assert.Equal(1, currentEarnings.Level);
        Assert.Equal(35000, currentEarnings.AmountMinor);

        Assert.Equal(150000, report.Totals.AssetsMinor);
        Assert.Equal(15000, report.Totals.LiabilitiesMinor);
        Assert.Equal(135000, report.Totals.EquityMinor);
        Assert.True(report.Totals.IsBalanced);

        var tree = FinancialStatementTreeBuilder.BuildBalanceSheet(
            report.Rows,
            session.Settings,
            [],
            CultureInfo.InvariantCulture);
        Assert.Equal(3, tree.Roots.Count);
        Assert.Equal("Assets", tree.Roots[0].Cells[0]);
        Assert.Equal("1,500.00", tree.Roots[0].Cells[1]);

        var assetGroupNode = Assert.Single(
            tree.Roots[0].Children ?? [],
            row => row.Cells[0] == "1000 Assets");
        Assert.Equal(1, assetGroupNode.Level);
        var cashNode = Assert.Single(
            assetGroupNode.Children ?? [],
            row => row.Cells[0] == "1100 Cash");
        Assert.Equal(2, cashNode.Level);
        Assert.Contains(
            tree.Roots[2].Children ?? [],
            row => row.Cells[0] == "Current year earnings");
    }

    [Fact]
    public async Task Balance_sheet_splits_prior_and_current_earnings_at_the_fiscal_year_start()
    {
        var settings = new BookSettings("Test Books", "USD", 2, 4, new DateOnly(2026, 1, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var capital = await InsertAsync(session, NewAccount("3000", "Capital", AccountType.Equity));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2025, 12, 31),
                "Opening balances",
                null,
                (cash, -100000),
                (capital, 100000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 2, 10),
                "Prior-year sale",
                null,
                (cash, -30000),
                (sales, 30000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 5, 10),
                "Current-year sale",
                null,
                (cash, -20000),
                (sales, 20000)));

        var report = await new BalanceSheetService().BuildAsync(
            session,
            new DateOnly(2026, 6, 30));

        var cashRow = report.Rows.Single(row => row.Code == "1000");
        Assert.Equal(150000, cashRow.AmountMinor);

        var capitalRow = report.Rows.Single(row => row.Code == "3000");
        Assert.Equal(100000, capitalRow.AmountMinor);

        var priorEarnings = report.Rows.Single(row => row.Name == "Retained earnings (prior years)");
        Assert.Equal(30000, priorEarnings.AmountMinor);

        var currentEarnings = report.Rows.Single(row => row.Name == "Current year earnings");
        Assert.Equal(20000, currentEarnings.AmountMinor);

        Assert.Equal(150000, report.Totals.AssetsMinor);
        Assert.Equal(0, report.Totals.LiabilitiesMinor);
        Assert.Equal(150000, report.Totals.EquityMinor);
        Assert.True(report.Totals.IsBalanced);
    }

    [Fact]
    public async Task Balance_sheet_as_of_is_inclusive_and_ignores_later_vouchers()
    {
        var settings = new BookSettings("Test Books", "USD", 2, 1, new DateOnly(2026, 1, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));

        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 6, 30),
                "On the as-of date",
                null,
                (cash, -1000),
                (sales, 1000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 7, 1),
                "After the as-of date",
                null,
                (cash, -2000),
                (sales, 2000)));

        var report = await new BalanceSheetService().BuildAsync(
            session,
            new DateOnly(2026, 6, 30));

        var cashRow = report.Rows.Single(row => row.Code == "1000");
        Assert.Equal(1000, cashRow.AmountMinor);

        var currentEarnings = report.Rows.Single(row => row.Name == "Current year earnings");
        Assert.Equal(1000, currentEarnings.AmountMinor);
        Assert.Equal(1000, report.Totals.AssetsMinor);
        Assert.Equal(1000, report.Totals.EquityMinor);
        Assert.True(report.Totals.IsBalanced);
    }

    [Fact]
    public async Task Balance_sheet_includes_inactive_accounts_with_balances()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var cashId = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var capital = await InsertAsync(session, NewAccount("3000", "Capital", AccountType.Equity));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cashId, -1000),
                (capital, 1000)));

        await new AccountRepository(session).DeactivateAsync(cashId);

        var report = await new BalanceSheetService().BuildAsync(
            session,
            new DateOnly(2026, 4, 30));

        var cashRow = report.Rows.Single(row => row.Code == "1000");
        Assert.Equal(1000, cashRow.AmountMinor);
        Assert.Equal(1000, report.Totals.AssetsMinor);
        Assert.True(report.Totals.IsBalanced);
    }

    [Fact]
    public async Task Balance_sheet_handles_an_as_of_date_at_the_calendar_minimum()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var report = await new BalanceSheetService().BuildAsync(session, DateOnly.MinValue);

        Assert.Equal(0, report.Totals.AssetsMinor);
        Assert.Equal(0, report.Totals.LiabilitiesMinor);
        Assert.Equal(0, report.Totals.EquityMinor);
        Assert.True(report.Totals.IsBalanced);

        var priorEarnings = report.Rows.Single(row => row.Name == "Retained earnings (prior years)");
        Assert.Equal(0, priorEarnings.AmountMinor);
    }

    [Fact]
    public async Task Balance_sheet_handles_the_minimum_date_when_the_fiscal_year_starts_later()
    {
        var settings = new BookSettings("Test Books", "USD", 2, 4, new DateOnly(2026, 1, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var report = await new BalanceSheetService().BuildAsync(session, DateOnly.MinValue);

        Assert.Equal(0, report.Totals.EquityMinor);
        Assert.True(report.Totals.IsBalanced);

        var currentEarnings = report.Rows.Single(row => row.Name == "Current year earnings");
        Assert.Equal(0, currentEarnings.AmountMinor);
    }
}
