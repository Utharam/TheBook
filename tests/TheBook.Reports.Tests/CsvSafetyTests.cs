using System.Text;
using TheBook.Contracts;
using TheBook.Core;

namespace TheBook.Reports.Tests;

public sealed class CsvSafetyTests : ReportTestBase
{
    private static ReportRenderContext Context() => new("Test Books", Settings());

    private static IReadOnlyList<IReadOnlyList<string>> ParseCsv(string csv)
    {
        var records = new List<IReadOnlyList<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < csv.Length && csv[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }

                continue;
            }

            if (c == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                record.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
            {
                record.Add(field.ToString());
                field.Clear();
                records.Add(record);
                record = [];
                i++;
            }
            else if (c == '\n')
            {
                record.Add(field.ToString());
                field.Clear();
                records.Add(record);
                record = [];
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }

        return records;
    }

    [Theory]
    [InlineData("=SUM(A1:A2)")]
    [InlineData("+SUM(A1:A2)")]
    [InlineData("-1+1")]
    [InlineData("@SUM(A1:A2)")]
    [InlineData("\tplain")]
    [InlineData("\t=cmd")]
    [InlineData("\rplain")]
    [InlineData("\r=cmd")]
    public void Formula_leading_text_is_neutralized(string value)
    {
        var rows = ParseCsv("Header\r\n" + CsvFormatting.Field(value));

        Assert.Equal(2, rows.Count);
        Assert.Equal("'" + value, rows[1][0]);
    }

    [Theory]
    [InlineData(" =1+1", "' =1+1")]
    [InlineData("   +SUM(A1:A2)", "'   +SUM(A1:A2)")]
    [InlineData(" \t@cmd", "' \t@cmd")]
    [InlineData("\n=1+1", "'\n=1+1")]
    [InlineData("  Cash", "  Cash")]
    public void Leading_whitespace_before_formula_is_neutralized(string value, string expected)
    {
        var rows = ParseCsv("Header\r\n" + CsvFormatting.Field(value));

        Assert.Equal(expected, rows[1][0]);
    }

    [Fact]
    public void Text_with_commas_quotes_and_newlines_keeps_rfc4180_quoting()
    {
        Assert.Equal("\"Cash, petty\"", CsvFormatting.Field("Cash, petty"));
        Assert.Equal("\"O'Brien \"\"Main\"\"\"", CsvFormatting.Field("O'Brien \"Main\""));
        Assert.Equal("\"Line 1\r\nLine 2\"", CsvFormatting.Field("Line 1\r\nLine 2"));
        Assert.Equal("\"Line 1\nLine 2\"", CsvFormatting.Field("Line 1\nLine 2"));
        Assert.Equal(string.Empty, CsvFormatting.Field(null));
        Assert.Equal(string.Empty, CsvFormatting.Field(string.Empty));
    }

    [Fact]
    public void Formula_with_separators_is_neutralized_and_quoted()
    {
        const string value = "=HYPERLINK(\"http://example.test\",\"click\")";

        Assert.Equal(
            "\"'=HYPERLINK(\"\"http://example.test\"\",\"\"click\"\")\"",
            CsvFormatting.Field(value));

        var rows = ParseCsv("Header\r\n" + CsvFormatting.Field(value));
        Assert.Equal("'" + value, rows[1][0]);

        var multiline = ParseCsv("Header\r\n" + CsvFormatting.Field("=SUM(A1,\nA2)"));
        Assert.Equal("'=SUM(A1,\nA2)", multiline[1][0]);
    }

    [Fact]
    public void Leading_quote_and_apostrophe_are_handled_without_double_prefixing()
    {
        Assert.Equal("\"\"\"=1+1\"", CsvFormatting.Field("\"=1+1"));
        Assert.Equal("'=1+1", CsvFormatting.Field("'=1+1"));
        Assert.Equal("'Already text", CsvFormatting.Field("'Already text"));

        var rows = ParseCsv("Header\r\n" + CsvFormatting.Field("\"=1+1"));
        Assert.Equal("\"=1+1", rows[1][0]);
    }

    [Fact]
    public void Normal_text_and_trusted_values_are_unchanged()
    {
        Assert.Equal("Cash", CsvFormatting.Field("Cash"));
        Assert.Equal("1000", CsvFormatting.Field("1000"));
        Assert.Equal("2026-04-02", CsvFormatting.Date(new DateOnly(2026, 4, 2)));
        Assert.Equal("-500.00", CsvFormatting.Amount(-50000, 2));
        Assert.Equal("0.00", CsvFormatting.Amount(0, 2));
        Assert.Equal("-1234.5", CsvFormatting.Amount(-12345, 1));
        Assert.Equal("1000.00", CsvFormatting.Amount(100000, 2));
    }

    [Fact]
    public void Trial_balance_csv_neutralizes_text_and_keeps_negative_amounts()
    {
        var report = new TrialBalanceReport(
            [
                new TrialBalanceRow(
                    Guid.NewGuid(),
                    null,
                    "=1000",
                    "=Assets, \"main\"",
                    AccountType.Asset,
                    true,
                    0,
                    -50000,
                    10000,
                    0,
                    -40000),
            ],
            new TrialBalanceTotals(50000, 50000, 10000, 10000, 40000, 40000, true));

        var rows = ParseCsv(new CsvTrialBalanceRenderer().Render(report, Context()));

        Assert.Equal("'=1000", rows[1][0]);
        Assert.Equal("'=Assets, \"main\"", rows[1][1]);
        Assert.Equal("Asset", rows[1][2]);
        Assert.Equal("-500.00", rows[1][3]);
        Assert.Equal("100.00", rows[1][4]);
        Assert.Equal("-400.00", rows[1][6]);
    }

    [Fact]
    public void Profit_and_loss_csv_neutralizes_text_and_keeps_negative_amounts()
    {
        var report = new ProfitAndLossReport(
            [
                new ProfitAndLossRow(
                    Guid.NewGuid(),
                    null,
                    "+4000",
                    "@Revenue, \"net\"",
                    AccountType.Revenue,
                    false,
                    0,
                    -20000),
            ],
            new ProfitAndLossTotals(80000, 0, 80000));

        var rows = ParseCsv(new CsvProfitAndLossRenderer().Render(report, Context()));

        Assert.Equal("'+4000", rows[1][0]);
        Assert.Equal("'@Revenue, \"net\"", rows[1][1]);
        Assert.Equal("Revenue", rows[1][2]);
        Assert.Equal("-200.00", rows[1][3]);
    }

    [Fact]
    public void Balance_sheet_csv_neutralizes_text_and_keeps_negative_amounts()
    {
        var report = new BalanceSheetReport(
            [
                new BalanceSheetRow(
                    BalanceSheetSection.Assets,
                    Guid.NewGuid(),
                    null,
                    "-1100",
                    "=Cash, \"main\"",
                    AccountType.Asset,
                    false,
                    2,
                    -10000,
                    false),
            ],
            new BalanceSheetTotals(135000, 0, 0, false));

        var rows = ParseCsv(new CsvBalanceSheetRenderer().Render(report, Context()));

        Assert.Equal("Assets", rows[1][0]);
        Assert.Equal("'-1100", rows[1][1]);
        Assert.Equal("'=Cash, \"main\"", rows[1][2]);
        Assert.Equal("2", rows[1][3]);
        Assert.Equal("-100.00", rows[1][4]);
    }

    [Fact]
    public void Ledger_csv_neutralizes_text_and_keeps_negative_balance()
    {
        var ledger = new LedgerReport(
            Guid.NewGuid(),
            -50000,
            [
                new LedgerLine(
                    Guid.NewGuid(),
                    new DateOnly(2026, 4, 2),
                    VoucherType.Journal,
                    "=JV-2026-0001",
                    "\t=cmd",
                    "+ReF\nnext",
                    10000,
                    0,
                    -40000),
            ],
            -40000);

        var rows = ParseCsv(new CsvLedgerRenderer().Render(ledger, Context()));

        Assert.Equal("2026-04-02", rows[1][0]);
        Assert.Equal("Journal", rows[1][1]);
        Assert.Equal("'=JV-2026-0001", rows[1][2]);
        Assert.Equal("'\t=cmd", rows[1][3]);
        Assert.Equal("'+ReF\nnext", rows[1][4]);
        Assert.Equal("100.00", rows[1][5]);
        Assert.Equal("0.00", rows[1][6]);
        Assert.Equal("-400.00", rows[1][7]);
    }

    [Fact]
    public void Daybook_csv_neutralizes_text_and_keeps_amounts()
    {
        var entry = new DaybookEntry(
            Guid.NewGuid(),
            VoucherType.Journal,
            "-JV-1",
            new DateOnly(2026, 4, 2),
            "@cash sale",
            "=1+1",
            1000,
            1000,
            []);

        var rows = ParseCsv(new CsvDaybookRenderer().Render([entry], Context()));

        Assert.Equal("2026-04-02", rows[1][0]);
        Assert.Equal("Journal", rows[1][1]);
        Assert.Equal("'-JV-1", rows[1][2]);
        Assert.Equal("'@cash sale", rows[1][3]);
        Assert.Equal("'=1+1", rows[1][4]);
        Assert.Equal("10.00", rows[1][5]);
        Assert.Equal("10.00", rows[1][6]);
    }

    [Fact]
    public void Csv_file_encoding_starts_with_single_utf8_bom_and_preserves_text()
    {
        var report = new TrialBalanceReport(
            [
                new TrialBalanceRow(
                    Guid.NewGuid(),
                    null,
                    "1000",
                    "₹ Café, नमस्ते",
                    AccountType.Asset,
                    false,
                    0,
                    -50000,
                    0,
                    0,
                    -50000),
            ],
            new TrialBalanceTotals(50000, 50000, 0, 0, 50000, 50000, true));
        var csv = new CsvTrialBalanceRenderer().Render(report, Context());
        var bytes = CsvFormatting.EncodeCsvFile(csv);

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        Assert.Equal((byte)'A', bytes[3]);
        Assert.Equal(csv, Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));

        using var reader = new StreamReader(
            new MemoryStream(bytes),
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);
        var decoded = reader.ReadToEnd();
        Assert.Equal(csv, decoded);

        var rows = ParseCsv(decoded);
        Assert.Equal("Account Name", rows[0][1]);
        Assert.Equal("₹ Café, नमस्ते", rows[1][1]);
        Assert.Equal("-500.00", rows[1][6]);
    }

    [Fact]
    public void Csv_file_encoding_does_not_duplicate_an_existing_bom()
    {
        const string csv = "Account Code,Account Name\r\n1000,₹ Café";
        var plain = CsvFormatting.EncodeCsvFile(csv);
        var prefixed = CsvFormatting.EncodeCsvFile("\uFEFF" + csv);
        var doublePrefixed = CsvFormatting.EncodeCsvFile("\uFEFF\uFEFF" + csv);

        Assert.Equal(plain, prefixed);
        Assert.Equal(plain, doublePrefixed);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, prefixed.Take(3).ToArray());
        Assert.Equal((byte)'A', prefixed[3]);
        Assert.Equal("\uFEFF" + csv, Encoding.UTF8.GetString(prefixed));
    }
}
