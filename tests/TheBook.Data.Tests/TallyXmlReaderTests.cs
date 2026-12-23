using System.Text;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Data.Tests;

public class TallyXmlReaderTests
{
    private const string Control = "\u0005";

    private static readonly string MastersXml = """
        <?xml version="1.0" encoding="UTF-16"?>
        <ENVELOPE>
          <HEADER>
            <TALLYREQUEST>Export Data</TALLYREQUEST>
          </HEADER>
          <BODY>
            <EXPORTDATA>
              <REQUESTDESC>
                <REPORTNAME>List of Accounts</REPORTNAME>
                <STATICVARIABLES>
                  <SVEXPORTFORMAT>$$SysName:XML</SVEXPORTFORMAT>
                  <SVCURRENTCOMPANY>Demo Co</SVCURRENTCOMPANY>
                </STATICVARIABLES>
              </REQUESTDESC>
              <REQUESTDATA>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <GROUP NAME="Current Assets" RESERVEDNAME="">
                    <PARENT/>
                    <ISREVENUE>No</ISREVENUE>
                    <ISDEEMEDPOSITIVE>Yes</ISDEEMEDPOSITIVE>
                    <ISDELETED>No</ISDELETED>
                  </GROUP>
                </TALLYMESSAGE>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <CURRENCY NAME="INR" RESERVEDNAME="">
                    <MAILINGNAME>INR</MAILINGNAME>
                    <EXPANDEDSYMBOL>₹</EXPANDEDSYMBOL>
                    <DECIMALPLACES>2</DECIMALPLACES>
                  </CURRENCY>
                </TALLYMESSAGE>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <LEDGER NAME="Rent &#13;&#10;" RESERVEDNAME="">
                    <PARENT>Indirect Expenses</PARENT>
                    <OPENINGBALANCE>-100.00</OPENINGBALANCE>
                    <ISDELETED>No</ISDELETED>
                  </LEDGER>
                </TALLYMESSAGE>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <LEDGER NAME="Unknown VAT" RESERVEDNAME="">
                    <PARENT>Indirect Expenses</PARENT>
                    <VATDEALERTYPE>&#4; Unknown</VATDEALERTYPE>
                    <ISDELETED>No</ISDELETED>
                  </LEDGER>
                </TALLYMESSAGE>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <COMPANY NAME="Demo Co">
                    <NAME>Demo Co</NAME>
                  </COMPANY>
                </TALLYMESSAGE>
              </REQUESTDATA>
            </EXPORTDATA>
          </BODY>
        </ENVELOPE>
        """;

    private static readonly string TransactionsXml = $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <ENVELOPE>
          <HEADER>
            <TALLYREQUEST>Export Data</TALLYREQUEST>
          </HEADER>
          <BODY>
            <EXPORTDATA>
              <REQUESTDESC>
                <REPORTNAME>Voucher Register</REPORTNAME>
                <STATICVARIABLES>
                  <SVEXPORTFORMAT>$$SysName:XML</SVEXPORTFORMAT>
                  <SVCURRENTCOMPANY>Demo Co</SVCURRENTCOMPANY>
                </STATICVARIABLES>
              </REQUESTDESC>
              <REQUESTDATA>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <VOUCHER REMOTEID="a1" VCHTYPE="Payment" ACTION="Create">
                    <DATE>20200401</DATE>
                    <NARRATION>  Rent paid  </NARRATION>
                    <VOUCHERTYPENAME>Payment</VOUCHERTYPENAME>
                    <VOUCHERNUMBER>1</VOUCHERNUMBER>
                    <REFERENCE>po1</REFERENCE>
                    <ISOPTIONAL>No</ISOPTIONAL>
                    <STATKEY>20200401-1{Control}</STATKEY>
                    <ALLLEDGERENTRIES.LIST>
                      <LEDGERNAME>Rent &#13;&#10;</LEDGERNAME>
                      <ISDEEMEDPOSITIVE>Yes</ISDEEMEDPOSITIVE>
                      <AMOUNT>-100.00</AMOUNT>
                    </ALLLEDGERENTRIES.LIST>
                    <ALLLEDGERENTRIES.LIST>
                      <LEDGERNAME>Cash</LEDGERNAME>
                      <ISDEEMEDPOSITIVE>No</ISDEEMEDPOSITIVE>
                      <AMOUNT>100.00</AMOUNT>
                    </ALLLEDGERENTRIES.LIST>
                  </VOUCHER>
                </TALLYMESSAGE>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <VOUCHER REMOTEID="a2" VCHTYPE="Sales" ACTION="Create">
                    <DATE>20200402</DATE>
                    <VOUCHERTYPENAME>Sales</VOUCHERTYPENAME>
                    <VOUCHERNUMBER>2</VOUCHERNUMBER>
                    <ISOPTIONAL>No</ISOPTIONAL>
                    <LEDGERENTRIES.LIST />
                    <LEDGERENTRIES.LIST>
                      <LEDGERNAME>Customer A</LEDGERNAME>
                      <AMOUNT>-200.00</AMOUNT>
                      <VATDEALERTYPE>&#4; Unknown</VATDEALERTYPE>
                    </LEDGERENTRIES.LIST>
                    <ALLINVENTORYENTRIES.LIST>
                      <STOCKITEMNAME>Widget</STOCKITEMNAME>
                      <AMOUNT>200.00</AMOUNT>
                      <ACCOUNTINGALLOCATIONS.LIST>
                        <LEDGERNAME>Sales</LEDGERNAME>
                        <AMOUNT>200.00</AMOUNT>
                      </ACCOUNTINGALLOCATIONS.LIST>
                    </ALLINVENTORYENTRIES.LIST>
                  </VOUCHER>
                </TALLYMESSAGE>
                <TALLYMESSAGE xmlns:UDF="TallyUDF">
                  <COMPANY NAME="Demo Co">
                    <NAME>Demo Co</NAME>
                  </COMPANY>
                </TALLYMESSAGE>
              </REQUESTDATA>
            </EXPORTDATA>
          </BODY>
        </ENVELOPE>
        """;

    [Fact]
    public async Task Reads_utf16_masters_with_crlf_names_currency_and_invalid_entities()
    {
        using var stream = Utf16(MastersXml);
        var result = await TallyXmlReader.ReadMastersAsync(stream);

        Assert.Equal("Demo Co", result.CompanyName);
        Assert.Equal("INR", result.BaseCurrencyCode);
        Assert.Equal(2, result.BaseCurrencyDecimals);

        var group = Assert.Single(result.Groups);
        Assert.Equal("Current Assets", group.RawName);
        Assert.Null(group.ParentName);
        Assert.False(group.IsRevenue);
        Assert.True(group.IsDeemedPositive);
        Assert.False(group.IsDeleted);

        var rent = Assert.Single(result.Ledgers, l => l.RawName.StartsWith("Rent"));
        Assert.Equal("Rent \r\n", rent.RawName);
        Assert.Equal("Indirect Expenses", rent.ParentName);
        Assert.Equal("-100.00", rent.OpeningBalanceText);
        Assert.False(rent.IsDeleted);

        var unknown = Assert.Single(result.Ledgers, l => l.RawName == "Unknown VAT");
        Assert.False(unknown.IsDeleted);
    }

    [Fact]
    public async Task Reads_utf8_transactions_with_invalid_entities_and_both_line_sources()
    {
        using var stream = Utf8Bom(TransactionsXml);
        var result = await TallyXmlReader.ReadTransactionsAsync(stream);

        Assert.Equal("Demo Co", result.CompanyName);
        Assert.Equal(2, result.Vouchers.Count);

        var payment = result.Vouchers[0];
        Assert.Equal("Payment", payment.TypeName);
        Assert.Equal("1", payment.VoucherNumber);
        Assert.Equal("20200401", payment.DateText);
        Assert.Equal("Rent paid", payment.Narration);
        Assert.Equal("po1", payment.Reference);
        Assert.False(payment.IsOptional);
        Assert.False(payment.IsVoid);
        Assert.False(payment.IsDeleted);
        Assert.False(payment.IsCancelled);
        Assert.False(payment.IsOpeningBalance);
        Assert.Equal(2, payment.LedgerLines.Count);
        Assert.Equal("Rent \r\n", payment.LedgerLines[0].LedgerName);
        Assert.Equal("-100.00", payment.LedgerLines[0].AmountText);
        Assert.Equal("Cash", payment.LedgerLines[1].LedgerName);
        Assert.Equal("100.00", payment.LedgerLines[1].AmountText);

        var sales = result.Vouchers[1];
        Assert.Equal("Sales", sales.TypeName);
        Assert.Equal(2, sales.LedgerLines.Count); // direct + allocation
        Assert.Equal("Customer A", sales.LedgerLines[0].LedgerName);
        Assert.Equal("-200.00", sales.LedgerLines[0].AmountText);
        Assert.Equal("Sales", sales.LedgerLines[1].LedgerName);
        Assert.Equal("200.00", sales.LedgerLines[1].AmountText);
    }

    [Fact]
    public async Task Sanitizes_invalid_hex_references_and_raw_control_characters()
    {
        const string control = "\u0001";
        var xml = $"""
            <ENVELOPE>
              <BODY>
                <IMPORTDATA>
                  <REQUESTDATA>
                    <TALLYMESSAGE>
                      <VOUCHER>
                        <VOUCHERTYPENAME>Journal</VOUCHERTYPENAME>
                        <VOUCHERNUMBER>7</VOUCHERNUMBER>
                        <NARRATION>a&#x0B;b&#X1F;c{control}d&#x0D;&#x0A;e</NARRATION>
                        <ALLLEDGERENTRIES.LIST>
                          <LEDGERNAME>Cash</LEDGERNAME>
                          <AMOUNT>10.00</AMOUNT>
                        </ALLLEDGERENTRIES.LIST>
                      </VOUCHER>
                    </TALLYMESSAGE>
                  </REQUESTDATA>
                </IMPORTDATA>
              </BODY>
            </ENVELOPE>
            """;

        var result = await TallyXmlReader.ReadTransactionsAsync(Utf8Bom(xml));

        var voucher = Assert.Single(result.Vouchers);
        Assert.Equal("abcd\r\ne", voucher.Narration);
    }

    [Fact]
    public async Task Rejects_xml_that_is_not_a_tally_envelope()
    {
        await Assert.ThrowsAsync<InvalidDataException>(
            () => TallyXmlReader.ReadMastersAsync(Utf8Bom("<ROOT />")));
        await Assert.ThrowsAsync<InvalidDataException>(
            () => TallyXmlReader.ReadTransactionsAsync(Utf8Bom("<ROOT />")));
    }

    [Fact]
    public async Task Empty_masters_and_swapped_real_shape_exports_report_no_ledgers_instead_of_empty_book()
    {
        const string emptyMastersXml = """
            <ENVELOPE>
              <HEADER>
                <TALLYREQUEST>Export Data</TALLYREQUEST>
              </HEADER>
              <BODY>
                <EXPORTDATA>
                  <REQUESTDESC>
                    <STATICVARIABLES>
                      <SVCURRENTCOMPANY>Empty Co</SVCURRENTCOMPANY>
                    </STATICVARIABLES>
                  </REQUESTDESC>
                  <REQUESTDATA />
                </EXPORTDATA>
              </BODY>
            </ENVELOPE>
            """;
        using (var emptyStream = Utf8Bom(emptyMastersXml))
        {
            var emptyMasters = await TallyXmlReader.ReadMastersAsync(emptyStream);
            Assert.Empty(emptyMasters.Ledgers);

            var plan = TallyXmlImportPlanner.Plan(
                emptyMasters,
                new TallyVoucherExport(null, []),
                ImportOptions());
            Assert.True(plan.HasErrors);
            Assert.Contains(
                plan.Errors,
                error => error.Contains("masters file contains no Tally ledgers", StringComparison.OrdinalIgnoreCase));
            Assert.Empty(plan.Accounts);
        }

        using var mastersAsTransactions = Utf16(MastersXml);
        using var transactionsAsMasters = Utf8Bom(TransactionsXml);
        var swappedMasters = await TallyXmlReader.ReadMastersAsync(transactionsAsMasters);
        var swappedTransactions = await TallyXmlReader.ReadTransactionsAsync(mastersAsTransactions);

        Assert.Empty(swappedMasters.Groups);
        Assert.Empty(swappedMasters.Ledgers);
        Assert.Empty(swappedTransactions.Vouchers);

        var swappedPlan = TallyXmlImportPlanner.Plan(
            swappedMasters,
            swappedTransactions,
            ImportOptions());
        Assert.True(swappedPlan.HasErrors);
        Assert.Contains(
            swappedPlan.Errors,
            error => error.Contains("masters file contains no Tally ledgers", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(swappedPlan.Accounts);
        Assert.Empty(swappedPlan.Vouchers);
    }

    private static TallyImportOptions ImportOptions() =>
        new("Imported Co", "INR", 2, 4, new DateOnly(2020, 4, 1));

    private static Stream Utf16(string xml) => WithBom(Encoding.Unicode, xml);

    private static Stream Utf8Bom(string xml) => WithBom(Encoding.UTF8, xml);

    private static MemoryStream WithBom(Encoding encoding, string xml)
    {
        var preamble = encoding.GetPreamble();
        var body = encoding.GetBytes(xml);
        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        return new MemoryStream(bytes);
    }
}
