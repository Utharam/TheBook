using TheBook.Contracts;
using TheBook.Core;

namespace TheBook.Reports.Tests;

public sealed class FinancialStatementRenderTests : ReportTestBase
{
    private static ReportRenderContext Context() => new("Test Books", Settings());

    private static ProfitAndLossReport ProfitAndLossReport() => new(
        [
            Row("4000", "Revenue", AccountType.Revenue, isGroup: true, level: 0, amount: 80000),
            Row("4100", "Sales", AccountType.Revenue, isGroup: false, level: 1, amount: 100000),
            Row("4900", "Discounts", AccountType.Revenue, isGroup: false, level: 1, amount: -20000),
        ],
        new ProfitAndLossTotals(80000, 0, 80000));

    private static ProfitAndLossRow Row(
        string code,
        string name,
        AccountType type,
        bool isGroup,
        int level,
        long amount) =>
        new(Guid.NewGuid(), null, code, name, type, isGroup, level, amount);

    private static BalanceSheetReport BalanceSheetReport() => new(
        [
            Section(BalanceSheetSection.Assets, "Assets", AccountType.Asset, 135000),
            new(
                BalanceSheetSection.Assets,
                Guid.NewGuid(),
                null,
                "1000",
                "Assets",
                AccountType.Asset,
                true,
                1,
                135000,
                false),
            new(
                BalanceSheetSection.Assets,
                Guid.NewGuid(),
                null,
                "1100",
                "Cash, petty",
                AccountType.Asset,
                false,
                2,
                145000,
                false),
            new(
                BalanceSheetSection.Assets,
                Guid.NewGuid(),
                null,
                "1590",
                "Accumulated depreciation",
                AccountType.Asset,
                false,
                2,
                -10000,
                false),
            Section(BalanceSheetSection.Liabilities, "Liabilities", AccountType.Liability, 15000),
            new(
                BalanceSheetSection.Liabilities,
                Guid.NewGuid(),
                null,
                "2000",
                "Accounts payable",
                AccountType.Liability,
                false,
                1,
                15000,
                false),
            Section(BalanceSheetSection.Equity, "Equity", AccountType.Equity, 135000),
            new(
                BalanceSheetSection.Equity,
                Guid.NewGuid(),
                null,
                "3000",
                "Capital",
                AccountType.Equity,
                false,
                1,
                100000,
                false),
            new(
                BalanceSheetSection.Equity,
                Guid.NewGuid(),
                null,
                string.Empty,
                "Retained earnings (prior years)",
                AccountType.Equity,
                false,
                1,
                0,
                true),
            new(
                BalanceSheetSection.Equity,
                Guid.NewGuid(),
                null,
                string.Empty,
                "Current year earnings",
                AccountType.Equity,
                false,
                1,
                35000,
                true),
        ],
        new BalanceSheetTotals(135000, 15000, 135000, true));

    private static BalanceSheetRow Section(
        BalanceSheetSection section,
        string name,
        AccountType type,
        long amount) =>
        new(section, Guid.NewGuid(), null, string.Empty, name, type, true, 0, amount, true);

    [Fact]
    public void Profit_and_loss_csv_has_header_and_natural_amounts()
    {
        var csv = new CsvProfitAndLossRenderer().Render(ProfitAndLossReport(), Context());
        var lines = csv.Replace("\r\n", "\n").Split('\n');

        Assert.Equal("Account Code,Account Name,Type,Amount", lines[0]);
        Assert.Equal(4, lines.Length);
        Assert.Equal("4000,Revenue,Revenue,800.00", lines[1]);
        Assert.Equal("4100,Sales,Revenue,1000.00", lines[2]);
        Assert.Equal("4900,Discounts,Revenue,-200.00", lines[3]);
    }

    [Fact]
    public void Balance_sheet_csv_has_section_levels_and_synthetic_rows()
    {
        var csv = new CsvBalanceSheetRenderer().Render(BalanceSheetReport(), Context());
        var lines = csv.Replace("\r\n", "\n").Split('\n');

        Assert.Equal("Section,Account Code,Account Name,Level,Amount", lines[0]);
        Assert.Equal(11, lines.Length);
        Assert.Equal("Assets,,Assets,0,1350.00", lines[1]);
        Assert.Equal("Assets,1000,Assets,1,1350.00", lines[2]);
        Assert.Equal("Assets,1100,\"Cash, petty\",2,1450.00", lines[3]);
        Assert.Equal("Assets,1590,Accumulated depreciation,2,-100.00", lines[4]);
        Assert.Equal("Liabilities,,Liabilities,0,150.00", lines[5]);
        Assert.Equal("Liabilities,2000,Accounts payable,1,150.00", lines[6]);
        Assert.Equal("Equity,,Equity,0,1350.00", lines[7]);
        Assert.Equal("Equity,3000,Capital,1,1000.00", lines[8]);
        Assert.Equal("Equity,,Retained earnings (prior years),1,0.00", lines[9]);
        Assert.Equal("Equity,,Current year earnings,1,350.00", lines[10]);
    }

    [Fact]
    public void Financial_statement_renderers_report_csv_format()
    {
        Assert.Equal("csv", new CsvProfitAndLossRenderer().Format);
        Assert.Equal("csv", new CsvBalanceSheetRenderer().Format);
    }
}
