using System.Text;
using Dapper;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Data.Tests;

public sealed class TallyXmlStreamingImporterTests : BookTest
{
    private const string MastersXml = """
        <ENVELOPE>
          <BODY>
            <EXPORTDATA>
              <REQUESTDESC>
                <STATICVARIABLES>
                  <SVCURRENTCOMPANY>Demo Co</SVCURRENTCOMPANY>
                </STATICVARIABLES>
              </REQUESTDESC>
              <REQUESTDATA>
                <TALLYMESSAGE>
                  <GROUP NAME="Current Assets">
                    <PARENT/>
                    <ISREVENUE>No</ISREVENUE>
                    <ISDEEMEDPOSITIVE>Yes</ISDEEMEDPOSITIVE>
                    <ISDELETED>No</ISDELETED>
                  </GROUP>
                </TALLYMESSAGE>
                <TALLYMESSAGE>
                  <GROUP NAME="Sales Accounts">
                    <PARENT/>
                    <ISREVENUE>Yes</ISREVENUE>
                    <ISDEEMEDPOSITIVE>No</ISDEEMEDPOSITIVE>
                    <ISDELETED>No</ISDELETED>
                  </GROUP>
                </TALLYMESSAGE>
                <TALLYMESSAGE>
                  <CURRENCY NAME="INR">
                    <MAILINGNAME>INR</MAILINGNAME>
                    <DECIMALPLACES>2</DECIMALPLACES>
                  </CURRENCY>
                </TALLYMESSAGE>
                <TALLYMESSAGE>
                  <LEDGER NAME="Cash">
                    <PARENT>Current Assets</PARENT>
                    <OPENINGBALANCE>-500.00</OPENINGBALANCE>
                    <ISDELETED>No</ISDELETED>
                  </LEDGER>
                </TALLYMESSAGE>
                <TALLYMESSAGE>
                  <LEDGER NAME="Sales">
                    <PARENT>Sales Accounts</PARENT>
                    <ISDELETED>No</ISDELETED>
                  </LEDGER>
                </TALLYMESSAGE>
              </REQUESTDATA>
            </EXPORTDATA>
          </BODY>
        </ENVELOPE>
        """;

    private const string TransactionsXml = """
        <ENVELOPE>
          <BODY>
            <EXPORTDATA>
              <REQUESTDESC>
                <STATICVARIABLES>
                  <SVCURRENTCOMPANY>Demo Co</SVCURRENTCOMPANY>
                </STATICVARIABLES>
              </REQUESTDESC>
              <REQUESTDATA>
                <TALLYMESSAGE>
                  <VOUCHER>
                    <VOUCHERTYPENAME>Payment</VOUCHERTYPENAME>
                    <VOUCHERNUMBER>1</VOUCHERNUMBER>
                    <DATE>20260405</DATE>
                    <NARRATION>Cash expense</NARRATION>
                    <ALLLEDGERENTRIES.LIST>
                      <LEDGERNAME>Cash</LEDGERNAME>
                      <AMOUNT>-100.00</AMOUNT>
                    </ALLLEDGERENTRIES.LIST>
                    <ALLLEDGERENTRIES.LIST>
                      <LEDGERNAME>Sales</LEDGERNAME>
                      <AMOUNT>100.00</AMOUNT>
                    </ALLLEDGERENTRIES.LIST>
                  </VOUCHER>
                </TALLYMESSAGE>
                <TALLYMESSAGE>
                  <VOUCHER>
                    <VOUCHERTYPENAME>Journal</VOUCHERTYPENAME>
                    <VOUCHERNUMBER>2</VOUCHERNUMBER>
                    <DATE>20260406</DATE>
                    <NARRATION>Cash sale</NARRATION>
                    <ALLLEDGERENTRIES.LIST>
                      <LEDGERNAME>Cash</LEDGERNAME>
                      <AMOUNT>-200.00</AMOUNT>
                    </ALLLEDGERENTRIES.LIST>
                    <ALLLEDGERENTRIES.LIST>
                      <LEDGERNAME>Sales</LEDGERNAME>
                      <AMOUNT>200.00</AMOUNT>
                    </ALLLEDGERENTRIES.LIST>
                  </VOUCHER>
                </TALLYMESSAGE>
              </REQUESTDATA>
            </EXPORTDATA>
          </BODY>
        </ENVELOPE>
        """;

    [Fact]
    public async Task Preview_streams_the_same_summary_and_errors_as_the_in_memory_plan()
    {
        var masters = await ReadMastersAsync(MastersXml);
        var transactionsPath = WriteXml("transactions.xml", TransactionsXml);
        var preview = await TallyXmlStreamingImporter.PreviewSuggestedAsync(
            masters, transactionsPath, new DateOnly(2026, 4, 1));

        var transactions = await ReadTransactionsAsync(TransactionsXml);
        var plan = TallyXmlImportPlanner.Plan(masters, transactions, preview.Options);

        Assert.Equal("Demo Co", preview.Options.BookName);
        Assert.Equal("INR", preview.Options.Currency);
        Assert.Equal(new DateOnly(2026, 4, 5), preview.Options.BooksStartDate);
        Assert.Equal(plan.Summary.GroupCount, preview.Summary.GroupCount);
        Assert.Equal(plan.Summary.LedgerCount, preview.Summary.LedgerCount);
        Assert.Equal(plan.Summary.OpeningLineCount, preview.Summary.OpeningLineCount);
        Assert.Equal(plan.Summary.OpeningDifferenceMinor, preview.Summary.OpeningDifferenceMinor);
        Assert.Equal(plan.Summary.OpeningDifferenceSide, preview.Summary.OpeningDifferenceSide);
        Assert.Equal(plan.Summary.ImportedVouchers, preview.Summary.ImportedVouchers);
        Assert.Equal(plan.Summary.SkippedVouchers, preview.Summary.SkippedVouchers);
        Assert.Equal(plan.Summary.Notes, preview.Summary.Notes);
        Assert.Equal(plan.Errors, preview.Errors);
        Assert.Equal(plan.TallyCompanyName, preview.TallyCompanyName);
        Assert.False(preview.HasErrors);
    }

    [Fact]
    public async Task Import_streams_into_a_new_book_with_bulk_writer_and_restores_indexes_and_journal_mode()
    {
        var masters = await ReadMastersAsync(MastersXml);
        var transactionsPath = WriteXml("transactions.xml", TransactionsXml);
        var preview = await TallyXmlStreamingImporter.PreviewSuggestedAsync(
            masters, transactionsPath, new DateOnly(2026, 4, 1));
        var options = preview.Options;
        var settings = SettingsFrom(options);
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var progress = new CollectingProgress();
        var result = await TallyXmlStreamingImporter.ImportIntoNewBookAsync(
            session, masters, transactionsPath, options, progress);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Equal(6, result.AccountsImported); // 2 masters groups + 2 ledgers + opening-difference pair
        Assert.Equal(3, result.VouchersImported); // opening + 2 transactions

        var accountCount = await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM accounts;");
        var voucherCount = await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vouchers;");
        var lineCount = await session.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM voucher_lines;");
        Assert.Equal(6, accountCount);
        Assert.Equal(3, voucherCount);
        Assert.Equal(6, lineCount);

        var numbers = (await session.Connection.QueryAsync<string>(
            "SELECT number FROM vouchers ORDER BY date, number;")).ToList();
        Assert.Equal(["OP-2026-0001", "PV-2026-0001", "JV-2026-0001"], numbers);

        var indexed = await session.Connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM sqlite_master
            WHERE type = 'index' AND name IN (
                'ux_vouchers_number', 'ux_vouchers_reversal', 'ux_vouchers_opening',
                'ix_vouchers_date', 'ix_vouchers_flow_run',
                'ix_voucher_lines_voucher', 'ix_voucher_lines_account');
            """);
        Assert.Equal(7, indexed);

        var journalMode = await session.Connection.ExecuteScalarAsync<string>("PRAGMA journal_mode;");
        Assert.Equal("delete", journalMode, ignoreCase: true);
        var integrity = await session.Connection.ExecuteScalarAsync<string>("PRAGMA integrity_check;");
        Assert.Equal("ok", integrity);
        var foreignKeyViolations = (await session.Connection.QueryAsync("PRAGMA foreign_key_check;")).ToList();
        Assert.Empty(foreignKeyViolations);

        var sequence = await session.Connection.ExecuteScalarAsync<int>(
            "SELECT next_value FROM number_sequences WHERE prefix = 'JV' AND fiscal_year = 2026;");
        Assert.Equal(2, sequence);
        Assert.NotEmpty(progress.Snapshots);
        Assert.Contains(progress.Snapshots, snapshot => snapshot.Phase == TallyImportPhase.Importing);
        Assert.Equal(3, progress.Snapshots[^1].VouchersWritten);
    }

    [Fact]
    public async Task Streaming_import_failure_removes_partial_new_book_via_library()
    {
        var masters = await ReadMastersAsync(MastersXml);
        var transactions = new StringBuilder(TransactionsXml[..TransactionsXml.IndexOf("<REQUESTDATA>", StringComparison.Ordinal)]);
        transactions.Append("<REQUESTDATA>");
        for (var i = 1; i <= TallyXmlStreamingImporter.BatchSize; i++)
        {
            AppendVoucher(transactions, "Journal", i, 20260406, -100, 100);
        }

        // The 501st voucher is unbalanced and arrives in the second batch after
        // the first batch has already been committed.
        AppendVoucher(transactions, "Journal", 501, 20260406, -100, 90);
        transactions.Append("</REQUESTDATA></EXPORTDATA></BODY></ENVELOPE>");
        var transactionsPath = WriteXml("large-invalid.xml", transactions.ToString());

        var preview = await TallyXmlStreamingImporter.PreviewAsync(
            masters,
            transactionsPath,
            new TallyImportOptions("Imported Co", "INR", 2, 4, new DateOnly(2026, 4, 1)));
        Assert.True(preview.HasErrors);

        var recentStore = Path.Combine(TempDirectory(), "settings.json");
        var library = new CompanyLibraryService(
            new RecentBooksStore(new AppSettingsStore(recentStore)));
        var bookPath = TempBook();
        var settings = SettingsFrom(preview.Options);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => library.CreateFromTallyAsync(
                bookPath, settings, masters, transactionsPath, preview.Options));

        Assert.Contains("do not balance", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(bookPath));
        Assert.False(File.Exists(bookPath + "-wal"));
        Assert.False(File.Exists(bookPath + "-shm"));
        Assert.Empty(await library.GetRecentAsync());
    }

    [Fact]
    public async Task Preview_reports_parentless_profit_and_loss_placeholder_referenced_by_a_voucher()
    {
        const string mastersXml = """
            <ENVELOPE><BODY><EXPORTDATA><REQUESTDESC><STATICVARIABLES>
              <SVCURRENTCOMPANY>Demo Co</SVCURRENTCOMPANY>
            </STATICVARIABLES></REQUESTDESC><REQUESTDATA>
              <TALLYMESSAGE><GROUP NAME="Indirect Expenses">
                <PARENT/><ISREVENUE>Yes</ISREVENUE><ISDEEMEDPOSITIVE>Yes</ISDEEMEDPOSITIVE>
                <ISDELETED>No</ISDELETED>
              </GROUP></TALLYMESSAGE>
              <TALLYMESSAGE><CURRENCY NAME="INR">
                <MAILINGNAME>INR</MAILINGNAME><DECIMALPLACES>2</DECIMALPLACES>
              </CURRENCY></TALLYMESSAGE>
              <TALLYMESSAGE><LEDGER NAME="Rent">
                <PARENT>Indirect Expenses</PARENT><ISDELETED>No</ISDELETED>
              </LEDGER></TALLYMESSAGE>
              <TALLYMESSAGE><LEDGER NAME="Profit &amp; Loss A/c">
                <PARENT/><ISDELETED>No</ISDELETED>
              </LEDGER></TALLYMESSAGE>
            </REQUESTDATA></EXPORTDATA></BODY></ENVELOPE>
            """;
        const string transactionsXml = """
            <ENVELOPE><BODY><EXPORTDATA><REQUESTDATA>
              <TALLYMESSAGE><VOUCHER>
                <VOUCHERTYPENAME>Payment</VOUCHERTYPENAME>
                <VOUCHERNUMBER>1</VOUCHERNUMBER>
                <DATE>20200405</DATE>
                <ALLLEDGERENTRIES.LIST>
                  <LEDGERNAME>Profit &amp; Loss A/c</LEDGERNAME><AMOUNT>-10.00</AMOUNT>
                </ALLLEDGERENTRIES.LIST>
                <ALLLEDGERENTRIES.LIST>
                  <LEDGERNAME>Rent</LEDGERNAME><AMOUNT>10.00</AMOUNT>
                </ALLLEDGERENTRIES.LIST>
              </VOUCHER></TALLYMESSAGE>
            </REQUESTDATA></EXPORTDATA></BODY></ENVELOPE>
            """;
        var masters = await ReadMastersAsync(mastersXml);
        var transactionsPath = WriteXml("transactions.xml", transactionsXml);
        var options = new TallyImportOptions("Demo Co", "INR", 2, 4, new DateOnly(2020, 4, 1));

        var preview = await TallyXmlStreamingImporter.PreviewAsync(masters, transactionsPath, options);
        var plan = TallyXmlImportPlanner.Plan(
            masters, await ReadTransactionsAsync(transactionsXml), options);

        Assert.NotEmpty(preview.Errors);
        Assert.Contains(preview.Errors, error =>
            error.Contains("parent group is missing", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(plan.Errors, preview.Errors);
        Assert.Equal(plan.Summary.LedgerCount, preview.Summary.LedgerCount);
        Assert.Equal(1, preview.Summary.LedgerCount);
    }

    [Fact]
    public async Task Cancelled_streaming_import_removes_the_new_book()
    {
        var masters = await ReadMastersAsync(MastersXml);
        var transactionsPath = WriteXml("transactions.xml", TransactionsXml);
        var options = new TallyImportOptions("Imported Co", "INR", 2, 4, new DateOnly(2026, 4, 1));
        var recentStore = Path.Combine(TempDirectory(), "settings.json");
        var library = new CompanyLibraryService(
            new RecentBooksStore(new AppSettingsStore(recentStore)));
        var bookPath = TempBook();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => library.CreateFromTallyAsync(
                bookPath,
                SettingsFrom(options),
                masters,
                transactionsPath,
                options,
                cancellationToken: cancellation.Token));

        Assert.False(File.Exists(bookPath));
        Assert.False(File.Exists(bookPath + "-wal"));
        Assert.Empty(await library.GetRecentAsync());
    }

    private static void AppendVoucher(
        StringBuilder builder, string type, int number, int date, int debit, int credit)
    {
        builder.Append("<TALLYMESSAGE><VOUCHER>")
            .Append("<VOUCHERTYPENAME>").Append(type).Append("</VOUCHERTYPENAME>")
            .Append("<VOUCHERNUMBER>").Append(number).Append("</VOUCHERNUMBER>")
            .Append("<DATE>").Append(date).Append("</DATE>")
            .Append("<ALLLEDGERENTRIES.LIST><LEDGERNAME>Cash</LEDGERNAME><AMOUNT>")
            .Append((debit / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
            .Append("</AMOUNT></ALLLEDGERENTRIES.LIST>")
            .Append("<ALLLEDGERENTRIES.LIST><LEDGERNAME>Sales</LEDGERNAME><AMOUNT>")
            .Append((credit / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
            .Append("</AMOUNT></ALLLEDGERENTRIES.LIST>")
            .Append("</VOUCHER></TALLYMESSAGE>");
    }

    private static BookSettings SettingsFrom(TallyImportOptions options) =>
        new(
            options.BookName,
            options.Currency,
            options.DecimalPlaces,
            options.FiscalYearStartMonth,
            options.BooksStartDate);

    private async Task<TallyMasterExport> ReadMastersAsync(string xml)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return await TallyXmlReader.ReadMastersAsync(stream);
    }

    private async Task<TallyVoucherExport> ReadTransactionsAsync(string xml)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return await TallyXmlReader.ReadTransactionsAsync(stream);
    }

    private string WriteXml(string fileName, string content)
    {
        var path = Path.Combine(TempDirectory(), fileName);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    private sealed class CollectingProgress : IProgress<TallyImportProgress>
    {
        private readonly List<TallyImportProgress> _snapshots = [];

        public IReadOnlyList<TallyImportProgress> Snapshots => _snapshots;

        public void Report(TallyImportProgress value)
        {
            lock (_snapshots)
            {
                _snapshots.Add(value);
            }
        }
    }
}
