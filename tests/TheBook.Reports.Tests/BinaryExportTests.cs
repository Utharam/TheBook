using System.IO;
using ClosedXML.Excel;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using TheBook.Contracts;
using TheBook.Core;

namespace TheBook.Reports.Tests;

public sealed class BinaryExportTests : ReportTestBase
{
    private static ReportRenderContext Context() => new("Test Books", Settings(), "2026-04-01 to 2026-04-30");

    private static TrialBalanceReport TbReport() => new(
        [
            new TrialBalanceRow(Guid.NewGuid(), null, "1000", "Assets", AccountType.Asset, true, 0, -50000, 10000, 0, -40000),
        ],
        new TrialBalanceTotals(50000, 50000, 10000, 10000, 40000, 40000, true));

    private static ProfitAndLossReport PlReport() => new(
        [new ProfitAndLossRow(Guid.NewGuid(), null, "4000", "Revenue", AccountType.Revenue, true, 0, 80000)],
        new ProfitAndLossTotals(80000, 0, 80000));

    private static BalanceSheetReport BsReport() => new(
        [
            new BalanceSheetRow(BalanceSheetSection.Assets, Guid.NewGuid(), null, string.Empty, "Assets", AccountType.Asset, true, 0, 135000, true),
            new BalanceSheetRow(BalanceSheetSection.Assets, Guid.NewGuid(), null, "1100", "Cash", AccountType.Asset, false, 1, 135000, false),
        ],
        new BalanceSheetTotals(135000, 0, 0, false));

    [Fact]
    public void Pdf_bytes_start_with_pdf_header()
    {
        var bytes = new PdfReportRenderer().Render(ReportDocumentBuilder.ForTrialBalance(TbReport(), Context()));
        Assert.True(bytes.Length > 100);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public void Pdf_opens_with_pdfsharp()
    {
        var bytes = new PdfReportRenderer().Render(ReportDocumentBuilder.ForProfitAndLoss(PlReport(), Context()));
        using var doc = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        Assert.True(doc.PageCount >= 1);
    }

    [Fact]
    public void Pdf_empty_report_is_valid()
    {
        var emptyTb = new TrialBalanceReport([], new TrialBalanceTotals(0, 0, 0, 0, 0, 0, true));
        var bytes = new PdfReportRenderer().Render(ReportDocumentBuilder.ForTrialBalance(emptyTb, Context()));
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
        using var doc = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        Assert.True(doc.PageCount >= 1);
    }

    [Fact]
    public void Xlsx_opens_with_closedxml()
    {
        var bytes = new XlsxReportRenderer().Render(ReportDocumentBuilder.ForBalanceSheet(BsReport(), Context()));
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        Assert.Equal("Balance Sheet", wb.Worksheets.First().Name);
    }

    [Fact]
    public void Xlsx_header_and_number_format()
    {
        var bytes = new XlsxReportRenderer().Render(ReportDocumentBuilder.ForTrialBalance(TbReport(), Context()));
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet("Trial Balance");
        Assert.Equal("Account", ws.Cell(7, 1).GetString());
        Assert.Equal("Opening", ws.Cell(7, 2).GetString());
        // number format on opening column
        Assert.Contains("Dr", ws.Cell(8, 2).Style.NumberFormat.Format);
    }

    [Fact]
    public void Xlsx_empty_report_has_note()
    {
        var emptyPl = new ProfitAndLossReport([], new ProfitAndLossTotals(0, 0, 0));
        var bytes = new XlsxReportRenderer().Render(ReportDocumentBuilder.ForProfitAndLoss(emptyPl, Context()));
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet("Profit & Loss");
        Assert.Contains("No data", ws.Cell(8, 1).GetString());
    }

    [Fact]
    public void Xlsx_trial_balance_reads_book_name_signs_and_zero_dash()
    {
        var report = new TrialBalanceReport(
            [
                new TrialBalanceRow(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, true, 0, -50000, 10000, 0, -40000),
                new TrialBalanceRow(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, 1, 0, 0, 0, 50000),
            ],
            new TrialBalanceTotals(50000, 50000, 10000, 10000, 40000, 40000, true));

        var bytes = new XlsxReportRenderer().Render(ReportDocumentBuilder.ForTrialBalance(report, Context()));
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet("Trial Balance");

        Assert.Equal("Test Books", ws.Cell(2, 1).GetString());

        // Debit row: Opening/Closing are Dr-positive.
        Assert.Equal(500m, ws.Cell(8, 2).GetValue<decimal>());
        Assert.Contains("Dr", ws.Cell(8, 2).Style.NumberFormat.Format);
        Assert.Equal(400m, ws.Cell(8, 5).GetValue<decimal>());
        Assert.Contains("Dr", ws.Cell(8, 5).Style.NumberFormat.Format);

        // Credit row: Closing is Cr -> negative.
        Assert.Equal(-500m, ws.Cell(9, 5).GetValue<decimal>());
        Assert.Contains("Cr", ws.Cell(9, 5).Style.NumberFormat.Format);

        // Zero credit cell is the dash, not numeric.
        Assert.Equal("—", ws.Cell(8, 4).GetString());

        // Print area is set.
        Assert.True(ws.PageSetup.PrintAreas.Any());
    }

    [Fact]
    public void Xlsx_trial_balance_scale_zero_and_three_decimals()
    {
        var report = new TrialBalanceReport(
            [
                new TrialBalanceRow(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, true, 0, -50000, 10000, 0, -40000),
            ],
            new TrialBalanceTotals(50000, 50000, 10000, 10000, 40000, 40000, true));

        var settings0 = new BookSettings("Test Books", "USD", 0, 1, new DateOnly(2026, 4, 1));
        var context0 = new ReportRenderContext("Test Books", settings0, "2026-04-01 to 2026-04-30");
        var bytes0 = new XlsxReportRenderer().Render(ReportDocumentBuilder.ForTrialBalance(report, context0));
        using var wb0 = new XLWorkbook(new MemoryStream(bytes0));
        var ws0 = wb0.Worksheet("Trial Balance");
        Assert.DoesNotContain(".", ws0.Cell(8, 2).Style.NumberFormat.Format);
        Assert.DoesNotContain(".", ws0.Cell(8, 3).Style.NumberFormat.Format);

        var settings3 = new BookSettings("Test Books", "USD", 3, 1, new DateOnly(2026, 4, 1));
        var context3 = new ReportRenderContext("Test Books", settings3, "2026-04-01 to 2026-04-30");
        var bytes3 = new XlsxReportRenderer().Render(ReportDocumentBuilder.ForTrialBalance(report, context3));
        using var wb3 = new XLWorkbook(new MemoryStream(bytes3));
        var ws3 = wb3.Worksheet("Trial Balance");
        Assert.Contains(".000", ws3.Cell(8, 2).Style.NumberFormat.Format);
        Assert.Contains(".000", ws3.Cell(8, 3).Style.NumberFormat.Format);
    }
}