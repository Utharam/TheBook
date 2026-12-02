using System.Globalization;
using TheBook.Contracts;
using TheBook.Core;

namespace TheBook.Reports.Tests;

public sealed class ReportDocumentTests : ReportTestBase
{
    private static ReportRenderContext Context(string period = "2026-04-01 to 2026-04-30") =>
        new("Test Books", Settings(), period);

    [Fact]
    public void Trial_balance_document_has_exact_columns_and_dr_cr()
    {
        var report = new TrialBalanceReport(
            [
                new TrialBalanceRow(Guid.NewGuid(), null, "1000", "Assets", AccountType.Asset, true, 0, -50000, 10000, 0, 40000),
                new TrialBalanceRow(Guid.NewGuid(), null, "1100", "Cash", AccountType.Asset, false, 1, -50000, 10000, 0, -40000),
            ],
            new TrialBalanceTotals(50000, 50000, 10000, 10000, 40000, 40000, true));

        var document = ReportDocumentBuilder.ForTrialBalance(report, Context());

        Assert.Equal("Trial Balance", document.Title);
        Assert.Equal("2026-04-01 to 2026-04-30", document.Period);
        Assert.Equal("Test Books", document.BookName);
        Assert.Equal(0, document.IndentColumn);
        Assert.Equal(["Account", "Opening", "Debit", "Credit", "Closing"], document.Columns.Select(c => c.Header).ToArray());
        Assert.Equal(2, document.Rows.Count);
        Assert.True(document.Rows[0].IsGroup);
        Assert.Equal(0, document.Rows[0].Level);
        Assert.Equal(1, document.Rows[1].Level);
        Assert.Contains("Dr", document.Rows[1].Cells[1].Text);
        Assert.Contains("Cr", document.Rows[0].Cells[4].Text);
        Assert.Equal(4, document.Totals.Count);
    }

    [Fact]
    public void Profit_and_loss_document_has_sections_and_loss_label()
    {
        var report = new ProfitAndLossReport(
            [
                new ProfitAndLossRow(Guid.NewGuid(), null, "4000", "Revenue", AccountType.Revenue, true, 0, 80000),
                new ProfitAndLossRow(Guid.NewGuid(), null, "4100", "Sales", AccountType.Revenue, false, 1, 100000),
                new ProfitAndLossRow(Guid.NewGuid(), null, "5000", "Expenses", AccountType.Expense, true, 0, 30000),
            ],
            new ProfitAndLossTotals(80000, 100000, -20000));

        var document = ReportDocumentBuilder.ForProfitAndLoss(report, Context());

        Assert.Equal("Profit & Loss", document.Title);
        Assert.Equal("Test Books", document.BookName);
        Assert.Equal(1, document.IndentColumn);
        Assert.Equal(["Code", "Account", "Amount"], document.Columns.Select(c => c.Header).ToArray());
        Assert.Contains(document.Rows, r => r.IsSection && r.Cells[1].Text == "Revenue");
        Assert.Contains(document.Rows, r => r.IsSection && r.Cells[1].Text == "Expenses");
        Assert.Equal("Loss", document.Totals.Last().Label);
    }

    [Fact]
    public void Balance_sheet_document_has_three_sections_and_synthetic_rows()
    {
        var report = new BalanceSheetReport(
            [
                new BalanceSheetRow(BalanceSheetSection.Assets, Guid.NewGuid(), null, string.Empty, "Assets", AccountType.Asset, true, 0, 135000, true),
                new BalanceSheetRow(BalanceSheetSection.Assets, Guid.NewGuid(), null, "1100", "Cash", AccountType.Asset, false, 1, 135000, false),
                new BalanceSheetRow(BalanceSheetSection.Liabilities, Guid.NewGuid(), null, string.Empty, "Liabilities", AccountType.Liability, true, 0, 15000, true),
                new BalanceSheetRow(BalanceSheetSection.Liabilities, Guid.NewGuid(), null, "2000", "Accounts payable", AccountType.Liability, false, 1, 15000, false),
                new BalanceSheetRow(BalanceSheetSection.Equity, Guid.NewGuid(), null, string.Empty, "Equity", AccountType.Equity, true, 0, 120000, true),
                new BalanceSheetRow(BalanceSheetSection.Equity, Guid.NewGuid(), null, "3000", "Capital", AccountType.Equity, false, 1, 100000, false),
                new BalanceSheetRow(BalanceSheetSection.Equity, Guid.NewGuid(), null, string.Empty, "Retained earnings (prior years)", AccountType.Equity, false, 1, 0, true),
                new BalanceSheetRow(BalanceSheetSection.Equity, Guid.NewGuid(), null, string.Empty, "Current year earnings", AccountType.Equity, false, 1, 20000, true),
            ],
            new BalanceSheetTotals(135000, 15000, 120000, false));

        var document = ReportDocumentBuilder.ForBalanceSheet(report, Context("as of 2026-04-30"));

        Assert.Equal("Balance Sheet", document.Title);
        Assert.Equal("Test Books", document.BookName);
        Assert.Equal(1, document.IndentColumn);
        Assert.Equal(3, document.Rows.Count(r => r.IsSection));
        Assert.Contains(document.Rows, r => r.Cells[1].Text == "Retained earnings (prior years)");
        Assert.Equal("Assets", document.Totals[0].Label);
        Assert.Equal("Liabilities", document.Totals[1].Label);
        Assert.Equal("Equity", document.Totals[2].Label);
        Assert.StartsWith("Out of balance", document.Totals[3].Label);
    }
}