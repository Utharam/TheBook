using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class RatioAnalysisTests : ReportTestBase
{
    private static readonly DateOnly PeriodStart = new(2026, 4, 1);
    private static readonly DateOnly PeriodEnd = new(2026, 4, 30);

    private static readonly string[] ExpectedKeys =
    [
        "net-profit-percent",
        "expense-ratio-percent",
        "debt-to-equity",
        "return-on-equity-percent",
        "current-ratio",
        "quick-ratio",
        "working-capital",
        "receivable-days",
        "payable-days",
        "gross-profit-percent",
    ];

    [Fact]
    public async Task Totals_ratios_are_ordered_available_and_formatted_from_a_real_book()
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

        var report = await new RatioAnalysisService().BuildAsync(session, PeriodStart, PeriodEnd);

        Assert.Equal(ExpectedKeys, report.Items.Select(item => item.Key).ToArray());
        Assert.Equal(4, report.AvailableItems.Count);
        Assert.Equal(6, report.UnavailableItems.Count);
        Assert.Equal(ExpectedKeys[..4], report.AvailableItems.Select(item => item.Key).ToArray());
        Assert.Equal(ExpectedKeys[4..], report.UnavailableItems.Select(item => item.Key).ToArray());

        var netProfit = report.Items[0];
        Assert.Equal("Net Profit %", netProfit.Title);
        Assert.Equal(RatioStatus.Available, netProfit.Status);
        Assert.Equal(RatioCategory.Profitability, netProfit.Category);
        Assert.Equal(RatioValueKind.Percent, netProfit.ValueKind);
        Assert.Equal(70.0m, netProfit.Value);
        Assert.Equal("70.0%", netProfit.ValueText);
        Assert.Equal(string.Empty, netProfit.Reason);
        Assert.Equal("Available", netProfit.StatusLabel);
        Assert.True(netProfit.IsAvailable);

        var expenseRatio = report.Items[1];
        Assert.Equal("Expense Ratio %", expenseRatio.Title);
        Assert.Equal(RatioStatus.Available, expenseRatio.Status);
        Assert.Equal(30.0m, expenseRatio.Value);
        Assert.Equal("30.0%", expenseRatio.ValueText);

        var debtToEquity = report.Items[2];
        Assert.Equal("Debt-to-Equity", debtToEquity.Title);
        Assert.Equal(RatioStatus.Available, debtToEquity.Status);
        Assert.Equal(RatioCategory.Leverage, debtToEquity.Category);
        Assert.Equal(RatioValueKind.Ratio, debtToEquity.ValueKind);
        Assert.Equal(0.111111m, Math.Round(debtToEquity.Value!.Value, 6));
        Assert.Equal("0.11 : 1", debtToEquity.ValueText);

        var returnOnEquity = report.Items[3];
        Assert.Equal("Return on Equity %", returnOnEquity.Title);
        Assert.Equal(RatioStatus.Available, returnOnEquity.Status);
        Assert.Equal(25.9259m, Math.Round(returnOnEquity.Value!.Value, 4));
        Assert.Equal("25.9%", returnOnEquity.ValueText);

        Assert.All(report.Items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Formula));
            Assert.False(string.IsNullOrWhiteSpace(item.Explanation));
        });

        var currentRatio = report.Items[4];
        Assert.Equal(RatioStatus.NeedsClassification, currentRatio.Status);
        Assert.Null(currentRatio.Value);
        Assert.Equal(string.Empty, currentRatio.ValueText);
        Assert.Equal("Needs more detail", currentRatio.StatusLabel);
        Assert.Equal(
            "This book's chart doesn't group current assets and current liabilities yet.",
            currentRatio.Reason);

        Assert.Equal(currentRatio.Reason, report.Items[5].Reason);
        Assert.Equal(currentRatio.Reason, report.Items[6].Reason);
        Assert.Equal(
            "This book's chart doesn't group sundry debtors yet.",
            report.Items[7].Reason);
        Assert.Equal(
            "This book's chart doesn't group sundry creditors and purchase accounts yet.",
            report.Items[8].Reason);
        Assert.Equal(
            "This book's chart doesn't group sales or direct income and purchases or direct expenses yet.",
            report.Items[9].Reason);

        Assert.Equal(RatioCategory.Liquidity, report.Items[5].Category);
        Assert.Equal(RatioCategory.Liquidity, report.Items[6].Category);
        Assert.Equal(RatioCategory.Efficiency, report.Items[7].Category);
        Assert.Equal(RatioCategory.Efficiency, report.Items[8].Category);
        Assert.Equal(RatioCategory.Profitability, report.Items[9].Category);

        // Building from the existing reports gives the same cards as BuildAsync.
        var balanceSheet = await new BalanceSheetService().BuildAsync(session, PeriodEnd);
        var profitAndLoss = await new ProfitAndLossService().BuildAsync(session, PeriodStart, PeriodEnd);
        var rebuilt = new RatioAnalysisService().Build(
            balanceSheet,
            profitAndLoss,
            session.Settings.DecimalPlaces,
            session.Settings.Currency);
        Assert.Equal(
            report.Items.Select(item => (item.Key, item.Status, item.Value, item.ValueText, item.Reason)),
            rebuilt.Items.Select(item => (item.Key, item.Status, item.Value, item.ValueText, item.Reason)));
    }

    [Fact]
    public async Task Tally_style_groups_enable_all_detail_ratios()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var assetsRoot = await InsertAsync(
            session,
            NewAccount("1", "Assets", AccountType.Asset, isGroup: true));
        var currentAssets = await InsertAsync(
            session,
            NewAccount("10", "Current Assets", AccountType.Asset, isGroup: true, parentId: assetsRoot));
        var cash = await InsertAsync(
            session,
            NewAccount("1000", "Cash", AccountType.Asset, parentId: currentAssets));
        var stockGroup = await InsertAsync(
            session,
            NewAccount("1010", "Stock-in-Hand", AccountType.Asset, isGroup: true, parentId: currentAssets));
        var stock = await InsertAsync(
            session,
            NewAccount("1011", "Closing stock", AccountType.Asset, parentId: stockGroup));
        var debtorsGroup = await InsertAsync(
            session,
            NewAccount("1020", "Sundry Debtors", AccountType.Asset, isGroup: true, parentId: currentAssets));
        var debtor = await InsertAsync(
            session,
            NewAccount("1021", "Debtor A", AccountType.Asset, parentId: debtorsGroup));
        var fixedAssets = await InsertAsync(
            session,
            NewAccount("11", "Fixed Assets", AccountType.Asset, isGroup: true, parentId: assetsRoot));
        var equipment = await InsertAsync(
            session,
            NewAccount("1100", "Equipment", AccountType.Asset, parentId: fixedAssets));

        var liabilitiesRoot = await InsertAsync(
            session,
            NewAccount("2", "Liabilities", AccountType.Liability, isGroup: true));
        var currentLiabilities = await InsertAsync(
            session,
            NewAccount("20", "Current Liabilities", AccountType.Liability, isGroup: true, parentId: liabilitiesRoot));
        var creditorsGroup = await InsertAsync(
            session,
            NewAccount("2010", "Sundry Creditors", AccountType.Liability, isGroup: true, parentId: currentLiabilities));
        var creditor = await InsertAsync(
            session,
            NewAccount("2011", "Creditor A", AccountType.Liability, parentId: creditorsGroup));

        var equityRoot = await InsertAsync(
            session,
            NewAccount("3", "Equity", AccountType.Equity, isGroup: true));
        var capital = await InsertAsync(
            session,
            NewAccount("3000", "Capital Account", AccountType.Equity, parentId: equityRoot));

        var revenueRoot = await InsertAsync(
            session,
            NewAccount("4", "Revenue", AccountType.Revenue, isGroup: true));
        var salesGroup = await InsertAsync(
            session,
            NewAccount("40", "Sales Accounts", AccountType.Revenue, isGroup: true, parentId: revenueRoot));
        var sales = await InsertAsync(
            session,
            NewAccount("4000", "Domestic sales", AccountType.Revenue, parentId: salesGroup));

        var expenseRoot = await InsertAsync(
            session,
            NewAccount("5", "Expenses", AccountType.Expense, isGroup: true));
        var purchaseGroup = await InsertAsync(
            session,
            NewAccount("50", "Purchase Accounts", AccountType.Expense, isGroup: true, parentId: expenseRoot));
        var purchases = await InsertAsync(
            session,
            NewAccount("5000", "Purchases", AccountType.Expense, parentId: purchaseGroup));
        var directExpensesGroup = await InsertAsync(
            session,
            NewAccount("51", "Direct Expenses", AccountType.Expense, isGroup: true, parentId: expenseRoot));
        var freight = await InsertAsync(
            session,
            NewAccount("5100", "Freight inward", AccountType.Expense, parentId: directExpensesGroup));
        var indirectExpensesGroup = await InsertAsync(
            session,
            NewAccount("52", "Indirect Expenses", AccountType.Expense, isGroup: true, parentId: expenseRoot));
        var rent = await InsertAsync(
            session,
            NewAccount("5200", "Rent", AccountType.Expense, parentId: indirectExpensesGroup));

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -100000),
                (equipment, -50000),
                (stock, -25000),
                (capital, 175000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Credit sale",
                null,
                (debtor, -200000),
                (sales, 200000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 6),
                "Credit purchase",
                null,
                (purchases, -80000),
                (creditor, 80000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 7),
                "Freight paid",
                null,
                (freight, -10000),
                (cash, 10000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 8),
                "Rent paid",
                null,
                (rent, -30000),
                (cash, 30000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 12),
                "Collection from debtor",
                null,
                (cash, -40000),
                (debtor, 40000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 15),
                "Payment to creditor",
                null,
                (creditor, -20000),
                (cash, 20000)));

        var report = await new RatioAnalysisService().BuildAsync(session, PeriodStart, PeriodEnd);

        Assert.Equal(ExpectedKeys, report.Items.Select(item => item.Key).ToArray());
        Assert.Equal(10, report.AvailableItems.Count);
        Assert.Empty(report.UnavailableItems);
        Assert.All(report.Items, item =>
        {
            Assert.Equal(RatioStatus.Available, item.Status);
            Assert.NotNull(item.Value);
            Assert.False(string.IsNullOrWhiteSpace(item.ValueText));
            Assert.Equal(string.Empty, item.Reason);
        });

        var byKey = report.Items.ToDictionary(item => item.Key);

        Assert.Equal(40.0m, byKey["net-profit-percent"].Value);
        Assert.Equal("40.0%", byKey["net-profit-percent"].ValueText);
        Assert.Equal(60.0m, byKey["expense-ratio-percent"].Value);
        Assert.Equal("60.0%", byKey["expense-ratio-percent"].ValueText);
        Assert.Equal(0.2353m, Math.Round(byKey["debt-to-equity"].Value!.Value, 4));
        Assert.Equal("0.24 : 1", byKey["debt-to-equity"].ValueText);
        Assert.Equal(31.3725m, Math.Round(byKey["return-on-equity-percent"].Value!.Value, 4));
        Assert.Equal("31.4%", byKey["return-on-equity-percent"].ValueText);

        Assert.Equal(4.4167m, Math.Round(byKey["current-ratio"].Value!.Value, 4));
        Assert.Equal("4.42 : 1", byKey["current-ratio"].ValueText);
        Assert.Equal(4.0m, byKey["quick-ratio"].Value);
        Assert.Equal("4.00 : 1", byKey["quick-ratio"].ValueText);
        Assert.Equal(2050.00m, byKey["working-capital"].Value);
        Assert.Equal("2,050.00", byKey["working-capital"].ValueText);
        Assert.Equal(RatioValueKind.Amount, byKey["working-capital"].ValueKind);
        Assert.Equal(292.0m, byKey["receivable-days"].Value);
        Assert.Equal("292.0 days", byKey["receivable-days"].ValueText);
        Assert.Equal(273.75m, byKey["payable-days"].Value);
        Assert.Equal("273.8 days", byKey["payable-days"].ValueText);
        Assert.Equal(55.0m, byKey["gross-profit-percent"].Value);
        Assert.Equal("55.0%", byKey["gross-profit-percent"].ValueText);
    }

    [Fact]
    public void Ledger_names_that_resemble_tally_groups_do_not_enable_detail_ratios()
    {
        var balanceSheet = new BalanceSheetReport(
            [
                Leaf(Guid.NewGuid(), null, "Current Assets", BalanceSheetSection.Assets, AccountType.Asset, 100000),
                Leaf(Guid.NewGuid(), null, "Current Liabilities", BalanceSheetSection.Liabilities, AccountType.Liability, 40000),
            ],
            new BalanceSheetTotals(100000, 40000, 60000, true));
        var profitAndLoss = new ProfitAndLossReport(
            [
                Leaf(Guid.NewGuid(), null, "Sales Accounts", AccountType.Revenue, 50000),
                Leaf(Guid.NewGuid(), null, "Purchase Accounts", AccountType.Expense, 20000),
            ],
            new ProfitAndLossTotals(50000, 20000, 30000));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);

        Assert.Equal(4, report.AvailableItems.Count);
        foreach (var key in ExpectedKeys[4..])
        {
            var item = Assert.Single(report.Items, candidate => candidate.Key == key);
            Assert.Equal(RatioStatus.NeedsClassification, item.Status);
            Assert.StartsWith("This book's chart doesn't group ", item.Reason);
            Assert.Null(item.Value);
            Assert.Equal(string.Empty, item.ValueText);
        }
    }

    [Fact]
    public async Task Empty_book_returns_only_honest_unavailable_items()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var report = await new RatioAnalysisService().BuildAsync(session, PeriodStart, PeriodEnd);

        Assert.Equal(ExpectedKeys, report.Items.Select(item => item.Key).ToArray());
        Assert.Empty(report.AvailableItems);
        Assert.Equal(10, report.UnavailableItems.Count);
        Assert.All(report.Items, item =>
        {
            Assert.Null(item.Value);
            Assert.Equal(string.Empty, item.ValueText);
            Assert.False(string.IsNullOrWhiteSpace(item.Reason));
            Assert.DoesNotContain("NaN", item.ValueText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Infinity", item.ValueText, StringComparison.OrdinalIgnoreCase);
        });

        var byKey = report.Items.ToDictionary(item => item.Key);
        Assert.Equal(RatioStatus.NotAvailable, byKey["net-profit-percent"].Status);
        Assert.Equal("No revenue in this period", byKey["net-profit-percent"].Reason);
        Assert.Equal(RatioStatus.NotAvailable, byKey["expense-ratio-percent"].Status);
        Assert.Equal("No revenue in this period", byKey["expense-ratio-percent"].Reason);
        Assert.Equal(RatioStatus.NotAvailable, byKey["debt-to-equity"].Status);
        Assert.Equal("Equity is zero or negative", byKey["debt-to-equity"].Reason);
        Assert.Equal(RatioStatus.NotAvailable, byKey["return-on-equity-percent"].Status);
        Assert.Equal("Equity is zero or negative", byKey["return-on-equity-percent"].Reason);
        foreach (var key in ExpectedKeys[4..])
        {
            Assert.Equal(RatioStatus.NeedsClassification, byKey[key].Status);
        }
    }

    [Fact]
    public async Task Zero_revenue_and_zero_liabilities_avoid_meaningless_zero_walls()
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
                (cash, -50000),
                (capital, 50000)));

        var report = await new RatioAnalysisService().BuildAsync(session, PeriodStart, PeriodEnd);
        var byKey = report.Items.ToDictionary(item => item.Key);

        Assert.Equal(RatioStatus.NotAvailable, byKey["net-profit-percent"].Status);
        Assert.Equal("No revenue in this period", byKey["net-profit-percent"].Reason);
        Assert.Equal(RatioStatus.NotAvailable, byKey["expense-ratio-percent"].Status);
        Assert.Equal("No revenue in this period", byKey["expense-ratio-percent"].Reason);

        Assert.Equal(RatioStatus.Available, byKey["debt-to-equity"].Status);
        Assert.Equal(0.0m, byKey["debt-to-equity"].Value);
        Assert.Equal("0.00 : 1", byKey["debt-to-equity"].ValueText);
        Assert.Equal(RatioStatus.Available, byKey["return-on-equity-percent"].Status);
        Assert.Equal(0.0m, byKey["return-on-equity-percent"].Value);
        Assert.Equal("0.0%", byKey["return-on-equity-percent"].ValueText);

        Assert.Equal(2, report.AvailableItems.Count);
        Assert.Equal(8, report.UnavailableItems.Count);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-30000L)]
    public void Zero_or_negative_equity_makes_leverage_and_return_unavailable(long equityMinor)
    {
        var balanceSheet = new BalanceSheetReport(
            [],
            new BalanceSheetTotals(10000, 10000 - equityMinor, equityMinor, true));
        var profitAndLoss = new ProfitAndLossReport(
            [],
            new ProfitAndLossTotals(100000, 60000, 40000));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);
        var byKey = report.Items.ToDictionary(item => item.Key);

        Assert.Equal(RatioStatus.Available, byKey["net-profit-percent"].Status);
        Assert.Equal(40.0m, byKey["net-profit-percent"].Value);
        Assert.Equal("40.0%", byKey["net-profit-percent"].ValueText);
        Assert.Equal(RatioStatus.Available, byKey["expense-ratio-percent"].Status);
        Assert.Equal(60.0m, byKey["expense-ratio-percent"].Value);

        Assert.Equal(RatioStatus.NotAvailable, byKey["debt-to-equity"].Status);
        Assert.Equal("Equity is zero or negative", byKey["debt-to-equity"].Reason);
        Assert.Null(byKey["debt-to-equity"].Value);
        Assert.Equal(RatioStatus.NotAvailable, byKey["return-on-equity-percent"].Status);
        Assert.Equal("Equity is zero or negative", byKey["return-on-equity-percent"].Reason);
        Assert.Null(byKey["return-on-equity-percent"].Value);
        Assert.Equal(2, report.AvailableItems.Count);
    }

    [Fact]
    public void Loss_is_shown_as_negative_percent_and_negative_return()
    {
        var balanceSheet = new BalanceSheetReport(
            [],
            new BalanceSheetTotals(70000, 0, 70000, true));
        var profitAndLoss = new ProfitAndLossReport(
            [],
            new ProfitAndLossTotals(100000, 130000, -30000));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);
        var byKey = report.Items.ToDictionary(item => item.Key);

        Assert.Equal(-30.0m, byKey["net-profit-percent"].Value);
        Assert.Equal("-30.0%", byKey["net-profit-percent"].ValueText);
        Assert.Equal(130.0m, byKey["expense-ratio-percent"].Value);
        Assert.Equal("130.0%", byKey["expense-ratio-percent"].ValueText);
        Assert.Equal(0.0m, byKey["debt-to-equity"].Value);
        Assert.Equal(-42.857143m, Math.Round(byKey["return-on-equity-percent"].Value!.Value, 6));
        Assert.Equal("-42.9%", byKey["return-on-equity-percent"].ValueText);
    }

    [Fact]
    public void Zero_current_liabilities_make_liquidity_ratios_unavailable_but_keep_working_capital()
    {
        var currentAssets = Guid.NewGuid();
        var currentLiabilities = Guid.NewGuid();
        var balanceSheet = new BalanceSheetReport(
            [
                Group(currentAssets, null, "Current Assets", BalanceSheetSection.Assets, AccountType.Asset),
                Leaf(Guid.NewGuid(), currentAssets, "Cash", BalanceSheetSection.Assets, AccountType.Asset, 100000),
                Group(currentLiabilities, null, "Current Liabilities", BalanceSheetSection.Liabilities, AccountType.Liability),
            ],
            new BalanceSheetTotals(100000, 0, 100000, true));
        var profitAndLoss = new ProfitAndLossReport([], new ProfitAndLossTotals(50000, 20000, 30000));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);
        var byKey = report.Items.ToDictionary(item => item.Key);

        Assert.Equal(RatioStatus.NotAvailable, byKey["current-ratio"].Status);
        Assert.Equal("Current liabilities are zero or negative", byKey["current-ratio"].Reason);
        Assert.Null(byKey["current-ratio"].Value);
        Assert.Equal(RatioStatus.NotAvailable, byKey["quick-ratio"].Status);
        Assert.Equal("Current liabilities are zero or negative", byKey["quick-ratio"].Reason);

        Assert.Equal(RatioStatus.Available, byKey["working-capital"].Status);
        Assert.Equal(1000.00m, byKey["working-capital"].Value);
        Assert.Equal("1,000.00", byKey["working-capital"].ValueText);
        Assert.Equal(RatioValueKind.Amount, byKey["working-capital"].ValueKind);
        Assert.Equal(RatioCategory.Liquidity, byKey["working-capital"].Category);
    }

    [Fact]
    public void Classification_ratios_with_zero_denominators_are_unavailable_with_reasons()
    {
        var currentAssets = Guid.NewGuid();
        var currentLiabilities = Guid.NewGuid();
        var debtorsGroup = Guid.NewGuid();
        var creditorsGroup = Guid.NewGuid();
        var balanceSheet = new BalanceSheetReport(
            [
                Group(currentAssets, null, "Current Assets", BalanceSheetSection.Assets, AccountType.Asset),
                Leaf(Guid.NewGuid(), currentAssets, "Cash", BalanceSheetSection.Assets, AccountType.Asset, 40000),
                Group(debtorsGroup, currentAssets, "Sundry Debtors", BalanceSheetSection.Assets, AccountType.Asset),
                Leaf(Guid.NewGuid(), debtorsGroup, "Debtor", BalanceSheetSection.Assets, AccountType.Asset, 10000),
                Group(currentLiabilities, null, "Current Liabilities", BalanceSheetSection.Liabilities, AccountType.Liability),
                Group(creditorsGroup, currentLiabilities, "Sundry Creditors", BalanceSheetSection.Liabilities, AccountType.Liability),
                Leaf(Guid.NewGuid(), creditorsGroup, "Creditor", BalanceSheetSection.Liabilities, AccountType.Liability, 5000),
            ],
            new BalanceSheetTotals(50000, 5000, 45000, true));
        var profitAndLoss = new ProfitAndLossReport(
            [
                Group(Guid.NewGuid(), null, "Sales Accounts", AccountType.Revenue),
                Group(Guid.NewGuid(), null, "Purchase Accounts", AccountType.Expense),
            ],
            new ProfitAndLossTotals(0, 0, 0));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);
        var byKey = report.Items.ToDictionary(item => item.Key);

        Assert.Equal(10.0m, byKey["current-ratio"].Value);
        Assert.Equal("10.00 : 1", byKey["current-ratio"].ValueText);
        Assert.Equal(10.0m, byKey["quick-ratio"].Value);
        Assert.Equal(450.00m, byKey["working-capital"].Value);
        Assert.Equal("450.00", byKey["working-capital"].ValueText);

        Assert.Equal(RatioStatus.NotAvailable, byKey["receivable-days"].Status);
        Assert.Equal("No revenue in this period", byKey["receivable-days"].Reason);
        Assert.Null(byKey["receivable-days"].Value);
        Assert.Equal(RatioStatus.NotAvailable, byKey["payable-days"].Status);
        Assert.Equal("No purchases in this period", byKey["payable-days"].Reason);
        Assert.Null(byKey["payable-days"].Value);
        Assert.Equal(RatioStatus.NotAvailable, byKey["gross-profit-percent"].Status);
        Assert.Equal("No direct income in this period", byKey["gross-profit-percent"].Reason);
        Assert.Null(byKey["gross-profit-percent"].Value);
    }

    [Fact]
    public void Gross_profit_needs_both_income_and_cost_classification()
    {
        var salesGroup = Guid.NewGuid();
        var balanceSheet = new BalanceSheetReport(
            [],
            new BalanceSheetTotals(100000, 0, 100000, true));
        var profitAndLoss = new ProfitAndLossReport(
            [
                Group(salesGroup, null, "Sales Accounts", AccountType.Revenue),
                Leaf(Guid.NewGuid(), salesGroup, "Sales", AccountType.Revenue, 100000),
            ],
            new ProfitAndLossTotals(100000, 0, 100000));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);

        var grossProfit = Assert.Single(report.Items, item => item.Key == "gross-profit-percent");
        Assert.Equal(RatioStatus.NeedsClassification, grossProfit.Status);
        Assert.Equal(
            "This book's chart doesn't group purchases or direct expenses yet.",
            grossProfit.Reason);
        Assert.Null(grossProfit.Value);

        var payableDays = Assert.Single(report.Items, item => item.Key == "payable-days");
        Assert.Equal(RatioStatus.NeedsClassification, payableDays.Status);
        Assert.Equal(
            "This book's chart doesn't group sundry creditors and purchase accounts yet.",
            payableDays.Reason);
    }

    [Fact]
    public void Gross_profit_uses_direct_income_and_direct_expenses_when_sales_groups_are_absent()
    {
        var incomeGroup = Guid.NewGuid();
        var expenseGroup = Guid.NewGuid();
        var balanceSheet = new BalanceSheetReport(
            [],
            new BalanceSheetTotals(200000, 0, 200000, true));
        var profitAndLoss = new ProfitAndLossReport(
            [
                Group(incomeGroup, null, "Direct Incomes", AccountType.Revenue),
                Leaf(Guid.NewGuid(), incomeGroup, "Consulting", AccountType.Revenue, 100000),
                Group(expenseGroup, null, "Direct Expenses", AccountType.Expense),
                Leaf(Guid.NewGuid(), expenseGroup, "Subcontract", AccountType.Expense, 25000),
            ],
            new ProfitAndLossTotals(100000, 25000, 75000));

        var report = new RatioAnalysisService().Build(balanceSheet, profitAndLoss);

        var grossProfit = Assert.Single(report.Items, item => item.Key == "gross-profit-percent");
        Assert.Equal(RatioStatus.Available, grossProfit.Status);
        Assert.Equal(75.0m, grossProfit.Value);
        Assert.Equal("75.0%", grossProfit.ValueText);
        Assert.Equal(string.Empty, grossProfit.Reason);
    }

    private static BalanceSheetRow Group(
        Guid id,
        Guid? parentId,
        string name,
        BalanceSheetSection section,
        AccountType type,
        long amountMinor = 0) =>
        new(section, id, parentId, string.Empty, name, type, true, 1, amountMinor, false);

    private static BalanceSheetRow Leaf(
        Guid id,
        Guid? parentId,
        string name,
        BalanceSheetSection section,
        AccountType type,
        long amountMinor) =>
        new(section, id, parentId, string.Empty, name, type, false, 2, amountMinor, false);

    private static ProfitAndLossRow Group(
        Guid id,
        Guid? parentId,
        string name,
        AccountType type,
        long amountMinor = 0) =>
        new(id, parentId, string.Empty, name, type, true, 0, amountMinor);

    private static ProfitAndLossRow Leaf(
        Guid id,
        Guid? parentId,
        string name,
        AccountType type,
        long amountMinor) =>
        new(id, parentId, string.Empty, name, type, false, 1, amountMinor);
}
