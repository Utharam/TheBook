using System.Text.Json;
using TheBook.Contracts;
using TheBook.Core;

namespace TheBook.Reports.Tests;

public sealed class RenderTests : ReportTestBase
{
    private static ReportRenderContext Context() => new("Test Books", Settings());

    private static TrialBalanceRow Row(
        string code,
        string name,
        long opening,
        long debit,
        long credit,
        long closing,
        bool isGroup = false,
        int level = 0) =>
        new(
            Guid.NewGuid(),
            null,
            code,
            name,
            AccountType.Asset,
            isGroup,
            level,
            opening,
            debit,
            credit,
            closing);

    private static TrialBalanceReport Report() => new(
        [
            Row("1000", "Assets", -50000, 10000, 0, -40000, isGroup: true),
            Row("1100", "Cash", -50000, 10000, 0, -40000, level: 1),
        ],
        new TrialBalanceTotals(50000, 50000, 10000, 10000, 40000, 40000, true));

    [Fact]
    public void Csv_renderer_has_header_and_rows()
    {
        var csv = new CsvTrialBalanceRenderer().Render(Report(), Context());
        var lines = csv.Replace("\r\n", "\n").Split('\n');

        Assert.Equal("Account Code,Account Name,Type,Opening,Debit,Credit,Closing", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Equal("1000,Assets,Asset,-500.00,100.00,0.00,-400.00", lines[1]);
        Assert.Equal("1100,Cash,Asset,-500.00,100.00,0.00,-400.00", lines[2]);
    }

    [Fact]
    public void Csv_renderer_quotes_fields_containing_separators()
    {
        var report = new TrialBalanceReport(
            [Row("1100", "Cash, petty", 0, 0, 0, 0)],
            new TrialBalanceTotals(0, 0, 0, 0, 0, 0, true));

        var csv = new CsvTrialBalanceRenderer().Render(report, Context());

        Assert.Contains("\"Cash, petty\"", csv);
    }

    [Fact]
    public void Daybook_and_ledger_csv_renderers()
    {
        var entry = new DaybookEntry(
            Guid.NewGuid(),
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            "Cash sale",
            "INV-1",
            1000,
            1000,
            []);
        var daybook = new CsvDaybookRenderer().Render([entry], Context());
        var daybookLines = daybook.Replace("\r\n", "\n").Split('\n');

        Assert.Equal("Date,Type,Number,Narration,Reference,Debit,Credit", daybookLines[0]);
        Assert.Equal("2026-04-02,Journal,JV-2026-0001,Cash sale,INV-1,10.00,10.00", daybookLines[1]);

        var ledger = new LedgerReport(
            Guid.NewGuid(),
            -50000,
            [
                new LedgerLine(
                    Guid.NewGuid(),
                    new DateOnly(2026, 4, 5),
                    VoucherType.Journal,
                    "JV-2026-0001",
                    "Cash sale",
                    "INV-1",
                    10000,
                    0,
                    -60000),
            ],
            -60000);
        var ledgerCsv = new CsvLedgerRenderer().Render(ledger, Context());
        var ledgerLines = ledgerCsv.Replace("\r\n", "\n").Split('\n');

        Assert.Equal("Date,Type,Number,Narration,Reference,Debit,Credit,Balance", ledgerLines[0]);
        Assert.Equal("2026-04-05,Journal,JV-2026-0001,Cash sale,INV-1,100.00,0.00,-600.00", ledgerLines[1]);
    }

    [Fact]
    public void Json_renderer_round_trips()
    {
        var report = Report();
        var json = new JsonTrialBalanceRenderer().Render(report, Context());

        Assert.Contains("\"rows\"", json);
        Assert.Contains("\"openingMinor\"", json);
        Assert.DoesNotContain("\"Rows\"", json);

        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
        };
        var roundTripped = JsonSerializer.Deserialize<TrialBalanceReport>(json, options);

        Assert.NotNull(roundTripped);
        Assert.Equal(report.Totals, roundTripped.Totals);
        Assert.Equal(report.Rows.Count, roundTripped.Rows.Count);
        for (var i = 0; i < report.Rows.Count; i++)
        {
            Assert.Equal(report.Rows[i], roundTripped.Rows[i]);
        }
    }

    [Fact]
    public void Renderers_report_their_formats()
    {
        Assert.Equal("csv", new CsvTrialBalanceRenderer().Format);
        Assert.Equal("json", new JsonTrialBalanceRenderer().Format);
        Assert.Equal("csv", new CsvDaybookRenderer().Format);
        Assert.Equal("csv", new CsvLedgerRenderer().Format);
    }
}
