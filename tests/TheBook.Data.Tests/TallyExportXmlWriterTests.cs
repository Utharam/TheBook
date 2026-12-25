using System.Globalization;
using System.Xml.Linq;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Data.Tests;

public sealed class TallyExportXmlWriterTests : BookTest
{
    [Fact]
    public async Task Writes_masters_and_transactions_with_tally_envelopes()
    {
        var settings = new BookSettings("Envelope Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var expenses = await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var capital = await AddLedgerAsync(session, "3000", "Capital", AccountType.Equity, equity.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);
        var officeCosts = await AddGroupAsync(session, "5100", "Office Costs", AccountType.Expense, expenses.Id);
        await AddLedgerAsync(session, "5110", "Stationery", AccountType.Expense, officeCosts.Id);

        await PostAsync(
            session,
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening balances",
            null,
            (cash.Id, -5000),
            (capital.Id, 5000));
        var journal = await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Cash sale",
            "INV-7",
            (cash.Id, -2500),
            (sales.Id, 2500));

        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));

        var folder = TempDirectory();
        var result = await TallyExportXmlWriter.WriteAsync(plan, folder);

        Assert.Equal("Masters.xml", TallyExportXmlWriter.MastersFileName);
        Assert.Equal("Transactions.xml", TallyExportXmlWriter.TransactionsFileName);
        Assert.Equal(Path.Combine(folder, TallyExportXmlWriter.MastersFileName), result.MastersPath);
        Assert.Equal(Path.Combine(folder, TallyExportXmlWriter.TransactionsFileName), result.TransactionsPath);
        Assert.True(File.Exists(result.MastersPath));
        Assert.True(File.Exists(result.TransactionsPath));

        var mastersText = await File.ReadAllTextAsync(result.MastersPath);
        var transactionsText = await File.ReadAllTextAsync(result.TransactionsPath);
        AssertUtf8XmlFile(result.MastersPath, mastersText);
        AssertUtf8XmlFile(result.TransactionsPath, transactionsText);
        Assert.DoesNotContain("SVCURRENTCOMPANY", mastersText);
        Assert.DoesNotContain("SVCURRENTCOMPANY", transactionsText);

        var masters = XDocument.Parse(mastersText);
        var mastersData = RequestData(masters, "All Masters");
        var message = Assert.Single(mastersData.Elements(), e => e.Name.LocalName == "TALLYMESSAGE");
        Assert.Equal("TallyUDF", (string?)message.Attribute(XNamespace.Xmlns + "UDF"));

        var group = Assert.Single(message.Elements(), e => e.Name.LocalName == "GROUP");
        Assert.Equal("GROUP", message.Elements().First().Name.LocalName);
        Assert.Equal("Office Costs", (string?)group.Attribute("NAME"));
        Assert.Equal("Create", (string?)group.Attribute("ACTION"));
        Assert.Equal("Office Costs", ChildValue(group, "NAME"));
        Assert.Equal("Indirect Expenses", ChildValue(group, "PARENT"));

        var ledgers = message.Elements().Where(e => e.Name.LocalName == "LEDGER").ToList();
        Assert.Equal(4, ledgers.Count);
        Assert.All(ledgers, ledger => Assert.Equal("Create", (string?)ledger.Attribute("ACTION")));
        Assert.DoesNotContain(ledgers, ledger => (string?)ledger.Attribute("NAME") is "Cash-in-Hand" or "Capital Account");

        var cashLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == "Cash");
        Assert.Equal("Cash", ChildValue(cashLedger, "NAME"));
        Assert.Equal("Cash-in-Hand", ChildValue(cashLedger, "PARENT"));
        Assert.Equal("-50.00", ChildValue(cashLedger, "OPENINGBALANCE"));

        var capitalLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == "Capital");
        Assert.Equal("Capital", ChildValue(capitalLedger, "NAME"));
        Assert.Equal("Capital Account", ChildValue(capitalLedger, "PARENT"));
        Assert.Equal("50.00", ChildValue(capitalLedger, "OPENINGBALANCE"));

        var salesLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == "Sales");
        Assert.Equal("Sales Accounts", ChildValue(salesLedger, "PARENT"));
        Assert.Null(ChildValue(salesLedger, "OPENINGBALANCE"));

        var stationeryLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == "Stationery");
        Assert.Equal("Office Costs", ChildValue(stationeryLedger, "PARENT"));
        Assert.Null(ChildValue(stationeryLedger, "OPENINGBALANCE"));

        var transactions = XDocument.Parse(transactionsText);
        var transactionsData = RequestData(transactions, "Vouchers");
        var voucherMessage = Assert.Single(transactionsData.Elements(), e => e.Name.LocalName == "TALLYMESSAGE");
        Assert.Equal("TallyUDF", (string?)voucherMessage.Attribute(XNamespace.Xmlns + "UDF"));
        var voucher = Assert.Single(voucherMessage.Elements(), e => e.Name.LocalName == "VOUCHER");
        Assert.Equal(journal.Number, ChildValue(voucher, "VOUCHERNUMBER"));
        Assert.Equal("Journal", ChildValue(voucher, "VOUCHERTYPENAME"));
        Assert.NotEqual(VoucherType.Opening.ToString(), ChildValue(voucher, "VCHTYPE"));
        Assert.Equal("20260402", ChildValue(voucher, "DATE"));
        Assert.DoesNotContain("20260331", transactionsText);
        Assert.DoesNotContain("OP-", transactionsText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_signs_dates_types_and_decimals_correctly()
    {
        var settings = new BookSettings("Signs Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var expenses = await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var bank = await AddLedgerAsync(session, "1010", "Bank", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "3000", "Capital", AccountType.Equity, equity.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);
        var purchases = await AddLedgerAsync(session, "5000", "Purchases", AccountType.Expense, expenses.Id);
        var rent = await AddLedgerAsync(session, "5100", "Rent", AccountType.Expense, expenses.Id);

        var journal = await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Cash sale",
            "INV-7",
            (cash.Id, -10000),
            (sales.Id, 10000));
        var receipt = await PostAsync(
            session,
            VoucherType.Receipt,
            new DateOnly(2026, 4, 3),
            null,
            null,
            (bank.Id, -3000),
            (sales.Id, 3000));
        var payment = await PostAsync(
            session,
            VoucherType.Payment,
            new DateOnly(2026, 4, 4),
            "Rent paid",
            null,
            (rent.Id, -1500),
            (bank.Id, 1500));
        var contra = await PostAsync(
            session,
            VoucherType.Contra,
            new DateOnly(2026, 4, 5),
            null,
            "TRF-1",
            (bank.Id, -2000),
            (cash.Id, 2000));
        var salesVoucher = await PostAsync(
            session,
            VoucherType.Sales,
            new DateOnly(2026, 4, 6),
            "Sales invoice",
            "S-1",
            (cash.Id, -12345),
            (sales.Id, 12345));
        var purchaseVoucher = await PostAsync(
            session,
            VoucherType.Purchase,
            new DateOnly(2026, 4, 7),
            null,
            null,
            (purchases.Id, -4567),
            (bank.Id, 4567));

        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));

        var result = await TallyExportXmlWriter.WriteAsync(plan, TempDirectory());
        var transactions = XDocument.Load(result.TransactionsPath);
        var vouchers = Descendants(transactions, "VOUCHER").ToList();
        Assert.Equal(
            new[]
            {
                journal.Number,
                receipt.Number,
                payment.Number,
                contra.Number,
                salesVoucher.Number,
                purchaseVoucher.Number,
            },
            vouchers.Select(voucher => ChildValue(voucher, "VOUCHERNUMBER")).ToArray());

        var voucherByNumber = vouchers.ToDictionary(
            voucher => ChildValue(voucher, "VOUCHERNUMBER")!,
            voucher => voucher);

        var journalElement = voucherByNumber[journal.Number];
        AssertVoucher(journalElement, "Journal", journal.Number, new DateOnly(2026, 4, 2));
        Assert.Equal("Cash sale", ChildValue(journalElement, "NARRATION"));
        Assert.Equal("INV-7", ChildValue(journalElement, "REFERENCE"));
        Assert.Null(ChildValue(journalElement, "ISINVOICE"));
        var journalEntries = Entries(journalElement, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, journalEntries.Count);
        Assert.Empty(Entries(journalElement, "LEDGERENTRIES.LIST"));
        AssertEntry(journalEntries[0], "Cash", "Yes", "-100.00");
        AssertEntry(journalEntries[1], "Sales", "No", "100.00");

        var receiptElement = voucherByNumber[receipt.Number];
        AssertVoucher(receiptElement, "Receipt", receipt.Number, new DateOnly(2026, 4, 3));
        Assert.Null(ChildValue(receiptElement, "NARRATION"));
        Assert.Null(ChildValue(receiptElement, "REFERENCE"));
        Assert.Null(ChildValue(receiptElement, "ISINVOICE"));
        var receiptEntries = Entries(receiptElement, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, receiptEntries.Count);
        Assert.Empty(Entries(receiptElement, "LEDGERENTRIES.LIST"));
        AssertEntry(receiptEntries[0], "Bank", "Yes", "-30.00");
        AssertEntry(receiptEntries[1], "Sales", "No", "30.00");

        var paymentElement = voucherByNumber[payment.Number];
        AssertVoucher(paymentElement, "Payment", payment.Number, new DateOnly(2026, 4, 4));
        Assert.Equal("Rent paid", ChildValue(paymentElement, "NARRATION"));
        Assert.Null(ChildValue(paymentElement, "REFERENCE"));
        var paymentEntries = Entries(paymentElement, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, paymentEntries.Count);
        AssertEntry(paymentEntries[0], "Rent", "Yes", "-15.00");
        AssertEntry(paymentEntries[1], "Bank", "No", "15.00");

        var contraElement = voucherByNumber[contra.Number];
        AssertVoucher(contraElement, "Contra", contra.Number, new DateOnly(2026, 4, 5));
        Assert.Null(ChildValue(contraElement, "NARRATION"));
        Assert.Equal("TRF-1", ChildValue(contraElement, "REFERENCE"));
        var contraEntries = Entries(contraElement, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, contraEntries.Count);
        AssertEntry(contraEntries[0], "Bank", "Yes", "-20.00");
        AssertEntry(contraEntries[1], "Cash", "No", "20.00");

        var salesElement = voucherByNumber[salesVoucher.Number];
        AssertVoucher(salesElement, "Sales", salesVoucher.Number, new DateOnly(2026, 4, 6));
        Assert.Equal("Sales invoice", ChildValue(salesElement, "NARRATION"));
        Assert.Equal("S-1", ChildValue(salesElement, "REFERENCE"));
        Assert.Equal("No", ChildValue(salesElement, "ISINVOICE"));
        Assert.Empty(Entries(salesElement, "ALLLEDGERENTRIES.LIST"));
        var salesEntries = Entries(salesElement, "LEDGERENTRIES.LIST");
        Assert.Equal(2, salesEntries.Count);
        AssertEntry(salesEntries[0], "Cash", "Yes", "-123.45");
        AssertEntry(salesEntries[1], "Sales", "No", "123.45");

        var purchaseElement = voucherByNumber[purchaseVoucher.Number];
        AssertVoucher(purchaseElement, "Purchase", purchaseVoucher.Number, new DateOnly(2026, 4, 7));
        Assert.Null(ChildValue(purchaseElement, "NARRATION"));
        Assert.Null(ChildValue(purchaseElement, "REFERENCE"));
        Assert.Equal("No", ChildValue(purchaseElement, "ISINVOICE"));
        Assert.Empty(Entries(purchaseElement, "ALLLEDGERENTRIES.LIST"));
        var purchaseEntries = Entries(purchaseElement, "LEDGERENTRIES.LIST");
        Assert.Equal(2, purchaseEntries.Count);
        AssertEntry(purchaseEntries[0], "Purchases", "Yes", "-45.67");
        AssertEntry(purchaseEntries[1], "Bank", "No", "45.67");

        // A 0-decimal book writes whole units with no decimal point or separators.
        var zeroSettings = new BookSettings("Zero Books", "INR", 0, 4, new DateOnly(2026, 4, 1));
        await using var zeroSession = await BookSession.CreateAsync(TempBook(), zeroSettings);
        var zeroAssets = await AddGroupAsync(zeroSession, "1", "Assets", AccountType.Asset);
        var zeroEquity = await AddGroupAsync(zeroSession, "3", "Equity", AccountType.Equity);
        var zeroRevenue = await AddGroupAsync(zeroSession, "4", "Revenue", AccountType.Revenue);
        var zeroCash = await AddLedgerAsync(zeroSession, "1000", "Cash", AccountType.Asset, zeroAssets.Id);
        var zeroCapital = await AddLedgerAsync(zeroSession, "3000", "Capital", AccountType.Equity, zeroEquity.Id);
        var zeroSales = await AddLedgerAsync(zeroSession, "4000", "Sales", AccountType.Revenue, zeroRevenue.Id);
        await PostAsync(
            zeroSession,
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening",
            null,
            (zeroCash.Id, -5000),
            (zeroCapital.Id, 5000));
        await PostAsync(
            zeroSession,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            null,
            null,
            (zeroCash.Id, -1234567),
            (zeroSales.Id, 1234567));

        var zeroPlan = await TallyExportPlanner.BuildAsync(zeroSession);
        Assert.False(zeroPlan.HasErrors, string.Join(Environment.NewLine, zeroPlan.Errors));
        Assert.Equal(0, zeroPlan.DecimalPlaces);
        var zeroResult = await TallyExportXmlWriter.WriteAsync(zeroPlan, TempDirectory());
        var zeroMasters = XDocument.Load(zeroResult.MastersPath);
        var zeroCashLedger = Assert.Single(
            Descendants(zeroMasters, "LEDGER"),
            ledger => (string?)ledger.Attribute("NAME") == "Cash");
        Assert.Equal("-5000", ChildValue(zeroCashLedger, "OPENINGBALANCE"));
        var zeroCapitalLedger = Assert.Single(
            Descendants(zeroMasters, "LEDGER"),
            ledger => (string?)ledger.Attribute("NAME") == "Capital");
        Assert.Equal("5000", ChildValue(zeroCapitalLedger, "OPENINGBALANCE"));
        var zeroVoucher = Assert.Single(Descendants(XDocument.Load(zeroResult.TransactionsPath), "VOUCHER"));
        var zeroEntries = Entries(zeroVoucher, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, zeroEntries.Count);
        AssertEntry(zeroEntries[0], "Cash", "Yes", "-1234567");
        AssertEntry(zeroEntries[1], "Sales", "No", "1234567");

        // A 4-decimal book keeps trailing zeros and never adds thousands separators.
        var fourSettings = new BookSettings("Four Books", "USD", 4, 4, new DateOnly(2026, 4, 1));
        await using var fourSession = await BookSession.CreateAsync(TempBook(), fourSettings);
        var fourAssets = await AddGroupAsync(fourSession, "1", "Assets", AccountType.Asset);
        var fourEquity = await AddGroupAsync(fourSession, "3", "Equity", AccountType.Equity);
        var fourRevenue = await AddGroupAsync(fourSession, "4", "Revenue", AccountType.Revenue);
        var fourCash = await AddLedgerAsync(fourSession, "1000", "Cash", AccountType.Asset, fourAssets.Id);
        var fourCapital = await AddLedgerAsync(fourSession, "3000", "Capital", AccountType.Equity, fourEquity.Id);
        var fourSales = await AddLedgerAsync(fourSession, "4000", "Sales", AccountType.Revenue, fourRevenue.Id);
        await PostAsync(
            fourSession,
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening",
            null,
            (fourCash.Id, -5000),
            (fourCapital.Id, 5000));
        await PostAsync(
            fourSession,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            null,
            null,
            (fourCash.Id, -1234567890),
            (fourSales.Id, 1234567890));

        var fourPlan = await TallyExportPlanner.BuildAsync(fourSession);
        Assert.False(fourPlan.HasErrors, string.Join(Environment.NewLine, fourPlan.Errors));
        Assert.Equal(4, fourPlan.DecimalPlaces);
        var fourResult = await TallyExportXmlWriter.WriteAsync(fourPlan, TempDirectory());
        var fourMasters = XDocument.Load(fourResult.MastersPath);
        var fourCashLedger = Assert.Single(
            Descendants(fourMasters, "LEDGER"),
            ledger => (string?)ledger.Attribute("NAME") == "Cash");
        Assert.Equal("-0.5000", ChildValue(fourCashLedger, "OPENINGBALANCE"));
        var fourCapitalLedger = Assert.Single(
            Descendants(fourMasters, "LEDGER"),
            ledger => (string?)ledger.Attribute("NAME") == "Capital");
        Assert.Equal("0.5000", ChildValue(fourCapitalLedger, "OPENINGBALANCE"));
        var fourVoucher = Assert.Single(Descendants(XDocument.Load(fourResult.TransactionsPath), "VOUCHER"));
        var fourEntries = Entries(fourVoucher, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, fourEntries.Count);
        AssertEntry(fourEntries[0], "Cash", "Yes", "-123456.7890");
        AssertEntry(fourEntries[1], "Sales", "No", "123456.7890");
    }

    [Fact]
    public async Task Escapes_xml_metacharacters_and_refuses_existing_files()
    {
        const string groupName = "R&D <Costs> \"Main\"";
        const string ledgerName = "Cash & \"Bank\" <1>";
        const string stationeryName = "Stationery > \"Ops\" & <2>";
        const string ownerName = "Owner's Equity > 0";
        const string narration = "Pay <A&B> \"quoted\" 'single'";
        const string reference = "REF<>&\"'";

        var settings = new BookSettings("Escape Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var expenses = await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);
        var customGroup = await AddGroupAsync(session, "5100", groupName, AccountType.Expense, expenses.Id);
        var cash = await AddLedgerAsync(session, "1000", ledgerName, AccountType.Asset, assets.Id);
        var stationery = await AddLedgerAsync(session, "5110", stationeryName, AccountType.Expense, customGroup.Id);
        var owner = await AddLedgerAsync(session, "3000", ownerName, AccountType.Equity, equity.Id);

        await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            narration,
            reference,
            (cash.Id, -1234),
            (owner.Id, 1234));

        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));

        var result = await TallyExportXmlWriter.WriteAsync(plan, TempDirectory());
        var mastersText = await File.ReadAllTextAsync(result.MastersPath);
        var transactionsText = await File.ReadAllTextAsync(result.TransactionsPath);
        Assert.Contains("&amp;", mastersText);
        Assert.Contains("&lt;", mastersText);
        Assert.Contains("&quot;", mastersText);
        Assert.DoesNotContain("R&D <Costs>", mastersText);
        Assert.Contains("&amp;", transactionsText);
        Assert.Contains("&lt;", transactionsText);

        var masters = XDocument.Parse(mastersText);
        var group = Assert.Single(Descendants(masters, "GROUP"));
        Assert.Equal(groupName, (string?)group.Attribute("NAME"));
        Assert.Equal(groupName, ChildValue(group, "NAME"));
        Assert.Equal("Indirect Expenses", ChildValue(group, "PARENT"));

        var ledgers = Descendants(masters, "LEDGER").ToList();
        var cashLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == ledgerName);
        Assert.Equal(ledgerName, ChildValue(cashLedger, "NAME"));
        Assert.Equal("Cash-in-Hand", ChildValue(cashLedger, "PARENT"));
        var stationeryLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == stationeryName);
        Assert.Equal(stationeryName, ChildValue(stationeryLedger, "NAME"));
        Assert.Equal(groupName, ChildValue(stationeryLedger, "PARENT"));
        var ownerLedger = Assert.Single(ledgers, ledger => (string?)ledger.Attribute("NAME") == ownerName);
        Assert.Equal(ownerName, ChildValue(ownerLedger, "NAME"));
        Assert.Equal("Capital Account", ChildValue(ownerLedger, "PARENT"));

        var transactions = XDocument.Parse(transactionsText);
        var voucher = Assert.Single(Descendants(transactions, "VOUCHER"));
        Assert.Equal(narration, ChildValue(voucher, "NARRATION"));
        Assert.Equal(reference, ChildValue(voucher, "REFERENCE"));
        var entries = Entries(voucher, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, entries.Count);
        Assert.Equal(ledgerName, ChildValue(entries[0], "LEDGERNAME"));
        Assert.Equal(ownerName, ChildValue(entries[1], "LEDGERNAME"));

        // Existing target files are refused without overwriting or creating the sibling.
        var existingMastersFolder = TempDirectory();
        var existingMastersPath = Path.Combine(existingMastersFolder, TallyExportXmlWriter.MastersFileName);
        await File.WriteAllTextAsync(existingMastersPath, "sentinel-masters");
        var mastersError = await Assert.ThrowsAsync<IOException>(
            () => TallyExportXmlWriter.WriteAsync(plan, existingMastersFolder));
        Assert.Contains("Masters.xml", mastersError.Message);
        Assert.Contains("already exists", mastersError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("sentinel-masters", await File.ReadAllTextAsync(existingMastersPath));
        Assert.False(File.Exists(Path.Combine(existingMastersFolder, TallyExportXmlWriter.TransactionsFileName)));
        Assert.Equal(existingMastersPath, Assert.Single(Directory.GetFileSystemEntries(existingMastersFolder)));

        var existingTransactionsFolder = TempDirectory();
        var existingTransactionsPath = Path.Combine(
            existingTransactionsFolder,
            TallyExportXmlWriter.TransactionsFileName);
        await File.WriteAllTextAsync(existingTransactionsPath, "sentinel-transactions");
        var transactionsError = await Assert.ThrowsAsync<IOException>(
            () => TallyExportXmlWriter.WriteAsync(plan, existingTransactionsFolder));
        Assert.Contains("Transactions.xml", transactionsError.Message);
        Assert.Contains("already exists", transactionsError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("sentinel-transactions", await File.ReadAllTextAsync(existingTransactionsPath));
        Assert.False(File.Exists(Path.Combine(existingTransactionsFolder, TallyExportXmlWriter.MastersFileName)));
        Assert.Equal(existingTransactionsPath, Assert.Single(Directory.GetFileSystemEntries(existingTransactionsFolder)));
    }

    [Fact]
    public async Task Refuses_error_plans_and_cleans_up_partial_output()
    {
        var errorSettings = new BookSettings("Error Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var errorSession = await BookSession.CreateAsync(TempBook(), errorSettings);
        var assets = await AddGroupAsync(errorSession, "1", "Assets", AccountType.Asset);
        await AddLedgerAsync(errorSession, "1000", "Cash-in-Hand", AccountType.Asset, assets.Id);
        var errorPlan = await TallyExportPlanner.BuildAsync(errorSession);
        Assert.True(errorPlan.HasErrors);

        var errorFolder = TempDirectory();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => TallyExportXmlWriter.WriteAsync(errorPlan, errorFolder));
        Assert.Empty(Directory.GetFileSystemEntries(errorFolder));

        var validPlan = await BuildSimplePlanAsync();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => TallyExportXmlWriter.WriteAsync(null!, errorFolder));
        await Assert.ThrowsAsync<ArgumentException>(
            () => TallyExportXmlWriter.WriteAsync(validPlan, "   "));

        var missingFolder = Path.Combine(TempDirectory(), "missing");
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => TallyExportXmlWriter.WriteAsync(validPlan, missingFolder));
        Assert.False(Directory.Exists(missingFolder));

        // A pre-existing directory named Transactions.xml blocks the export and leaves no Masters.xml.
        var transactionsConflictFolder = TempDirectory();
        var transactionsConflictPath = Path.Combine(
            transactionsConflictFolder,
            TallyExportXmlWriter.TransactionsFileName);
        Directory.CreateDirectory(transactionsConflictPath);
        var transactionsConflict = await Assert.ThrowsAsync<IOException>(
            () => TallyExportXmlWriter.WriteAsync(validPlan, transactionsConflictFolder));
        Assert.Contains("Transactions.xml", transactionsConflict.Message);
        Assert.Contains("already exists", transactionsConflict.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(transactionsConflictFolder, TallyExportXmlWriter.MastersFileName)));
        Assert.True(Directory.Exists(transactionsConflictPath));
        Assert.Equal(transactionsConflictPath, Assert.Single(Directory.GetFileSystemEntries(transactionsConflictFolder)));

        // A pre-existing directory named Masters.xml blocks the export and leaves no Transactions.xml.
        var mastersConflictFolder = TempDirectory();
        var mastersConflictPath = Path.Combine(mastersConflictFolder, TallyExportXmlWriter.MastersFileName);
        Directory.CreateDirectory(mastersConflictPath);
        var mastersConflict = await Assert.ThrowsAsync<IOException>(
            () => TallyExportXmlWriter.WriteAsync(validPlan, mastersConflictFolder));
        Assert.Contains("Masters.xml", mastersConflict.Message);
        Assert.Contains("already exists", mastersConflict.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(mastersConflictFolder, TallyExportXmlWriter.TransactionsFileName)));
        Assert.Equal(mastersConflictPath, Assert.Single(Directory.GetFileSystemEntries(mastersConflictFolder)));

        var cancelledFolder = TempDirectory();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => TallyExportXmlWriter.WriteAsync(
                validPlan,
                cancelledFolder,
                new CancellationToken(canceled: true)));
        Assert.Empty(Directory.GetFileSystemEntries(cancelledFolder));

        // A failure while writing transactions removes both temp files and any partial masters output.
        var invalidVoucherPlan = validPlan with
        {
            Vouchers =
            [
                new TallyExportVoucher(
                    (VoucherType)99,
                    "BAD-1",
                    new DateOnly(2026, 4, 2),
                    null,
                    null,
                    [new TallyExportLine("Cash", -100), new TallyExportLine("Sales", 100)]),
            ],
        };
        var cleanupFolder = TempDirectory();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => TallyExportXmlWriter.WriteAsync(invalidVoucherPlan, cleanupFolder));
        Assert.Empty(Directory.GetFileSystemEntries(cleanupFolder));
    }

    [Fact]
    public async Task Writes_reversed_opening_voucher_as_journal_on_reversal_date()
    {
        var settings = new BookSettings("Reversal Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var capital = await AddLedgerAsync(session, "3000", "Capital", AccountType.Equity, equity.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);

        var opening = await PostAsync(
            session,
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening balances",
            null,
            (cash.Id, -50000),
            (capital.Id, 50000));
        var reversal = await new PostingService(session).ReverseAsync(
            opening.Id, new DateOnly(2026, 4, 1), "Reverse opening");
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));
        var replacement = await PostAsync(
            session,
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Replacement opening",
            null,
            (cash.Id, -70000),
            (capital.Id, 70000));
        var journal = await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Sale entry",
            null,
            (cash.Id, -1000),
            (sales.Id, 1000));

        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));

        var result = await TallyExportXmlWriter.WriteAsync(plan, TempDirectory());
        var transactionsText = await File.ReadAllTextAsync(result.TransactionsPath);
        Assert.DoesNotContain(replacement.Number, transactionsText, StringComparison.Ordinal);

        var transactions = XDocument.Parse(transactionsText);
        var vouchers = Descendants(transactions, "VOUCHER").ToList();
        Assert.Equal(
            new[] { reversal.Voucher!.Number, journal.Number },
            vouchers.Select(voucher => ChildValue(voucher, "VOUCHERNUMBER")).ToArray());

        var reversalElement = vouchers[0];
        AssertVoucher(reversalElement, "Journal", reversal.Voucher.Number, new DateOnly(2026, 4, 1));
        Assert.Equal("Journal", (string?)reversalElement.Attribute("VCHTYPE"));
        Assert.Equal("20260401", ChildValue(reversalElement, "DATE"));
        Assert.Empty(Entries(reversalElement, "LEDGERENTRIES.LIST"));
        var reversalEntries = Entries(reversalElement, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, reversalEntries.Count);
        AssertEntry(reversalEntries[0], "Cash", "No", "500.00");
        AssertEntry(reversalEntries[1], "Capital", "Yes", "-500.00");

        var journalElement = vouchers[1];
        AssertVoucher(journalElement, "Journal", journal.Number, new DateOnly(2026, 4, 2));
        var journalEntries = Entries(journalElement, "ALLLEDGERENTRIES.LIST");
        Assert.Equal(2, journalEntries.Count);
        AssertEntry(journalEntries[0], "Cash", "Yes", "-10.00");
        AssertEntry(journalEntries[1], "Sales", "No", "10.00");
    }

    [Fact]
    public async Task Refuses_plans_with_decimal_places_outside_supported_range()
    {
        var plan = await BuildSimplePlanAsync();

        foreach (var decimalPlaces in new[] { -1, 5 })
        {
            var folder = TempDirectory();
            var invalidPlan = plan with { DecimalPlaces = decimalPlaces };
            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => TallyExportXmlWriter.WriteAsync(invalidPlan, folder));
            Assert.Contains("decimal places", error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("0 to 4", error.Message, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFileSystemEntries(folder));
        }
    }

    [Fact]
    public async Task Writes_empty_book_envelopes_without_masters_or_vouchers()
    {
        var settings = new BookSettings("Empty Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));

        var result = await TallyExportXmlWriter.WriteAsync(plan, TempDirectory());

        var masters = XDocument.Load(result.MastersPath);
        var mastersData = RequestData(masters, "All Masters");
        var message = Assert.Single(mastersData.Elements(), e => e.Name.LocalName == "TALLYMESSAGE");
        Assert.Equal("TallyUDF", (string?)message.Attribute(XNamespace.Xmlns + "UDF"));
        Assert.Empty(message.Elements());

        var transactions = XDocument.Load(result.TransactionsPath);
        var transactionsData = RequestData(transactions, "Vouchers");
        Assert.Empty(transactionsData.Elements());
    }

    private async Task<TallyExportPlan> BuildSimplePlanAsync()
    {
        var settings = new BookSettings("Writer Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);
        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);
        await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Sale",
            "R-1",
            (cash.Id, -10000),
            (sales.Id, 10000));
        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        return plan;
    }

    private static void AssertUtf8XmlFile(string path, string text)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 2);
        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", text);
    }

    private static XElement RequestData(XDocument document, string expectedReportName)
    {
        Assert.Equal("ENVELOPE", document.Root!.Name.LocalName);
        var header = Child(document.Root, "HEADER");
        Assert.Equal("Import Data", ChildValue(header, "TALLYREQUEST"));
        var body = Child(document.Root, "BODY");
        var importData = Child(body, "IMPORTDATA");
        var requestDesc = Child(importData, "REQUESTDESC");
        Assert.Equal(expectedReportName, ChildValue(requestDesc, "REPORTNAME"));
        return Child(importData, "REQUESTDATA");
    }

    private static XElement Child(XElement parent, string localName) =>
        Assert.Single(parent.Elements(), element => element.Name.LocalName == localName);

    private static string? ChildValue(XElement element, string localName)
    {
        var matches = element.Elements().Where(child => child.Name.LocalName == localName).ToList();
        return matches.Count == 0 ? null : Assert.Single(matches).Value;
    }

    private static IEnumerable<XElement> Descendants(XContainer container, string localName) =>
        container.Descendants().Where(element => element.Name.LocalName == localName);

    private static List<XElement> Entries(XElement voucher, string elementName) =>
        voucher.Elements().Where(element => element.Name.LocalName == elementName).ToList();

    private static void AssertVoucher(XElement voucher, string type, string number, DateOnly date)
    {
        Assert.Equal(type, (string?)voucher.Attribute("VCHTYPE"));
        Assert.Equal("Create", (string?)voucher.Attribute("ACTION"));
        Assert.Equal("Accounting Voucher View", (string?)voucher.Attribute("OBJVIEW"));
        Assert.Equal(date.ToString("yyyyMMdd", CultureInfo.InvariantCulture), ChildValue(voucher, "DATE"));
        Assert.Equal(type, ChildValue(voucher, "VOUCHERTYPENAME"));
        Assert.Equal(number, ChildValue(voucher, "VOUCHERNUMBER"));
        Assert.Equal("Accounting Voucher View", ChildValue(voucher, "PERSISTEDVIEW"));
    }

    private static void AssertEntry(
        XElement entry,
        string ledgerName,
        string isDeemedPositive,
        string amount)
    {
        Assert.Equal(ledgerName, ChildValue(entry, "LEDGERNAME"));
        Assert.Equal(isDeemedPositive, ChildValue(entry, "ISDEEMEDPOSITIVE"));
        Assert.Equal(amount, ChildValue(entry, "AMOUNT"));
    }

    private static async Task<Account> AddAccountAsync(
        BookSession session,
        string code,
        string name,
        AccountType type,
        bool isGroup,
        Guid? parentId)
    {
        var account = new Account(
            Guid.NewGuid(), parentId, code, name, type, isGroup, true, null);
        return await new AccountRepository(session).InsertAsync(account);
    }

    private static Task<Account> AddGroupAsync(
        BookSession session,
        string code,
        string name,
        AccountType type,
        Guid? parentId = null) =>
        AddAccountAsync(session, code, name, type, isGroup: true, parentId);

    private static Task<Account> AddLedgerAsync(
        BookSession session,
        string code,
        string name,
        AccountType type,
        Guid? parentId = null) =>
        AddAccountAsync(session, code, name, type, isGroup: false, parentId);

    private static async Task<Voucher> PostAsync(
        BookSession session,
        VoucherType type,
        DateOnly date,
        string? narration,
        string? reference,
        params (Guid AccountId, long AmountMinor)[] lines)
    {
        var draft = new VoucherDraft(
            type,
            date,
            narration,
            reference,
            lines.Select(line => new VoucherLineDraft(line.AccountId, line.AmountMinor, null)).ToList());
        var service = new PostingService(session);
        var result = type == VoucherType.Opening
            ? await service.PostOpeningAsync(draft)
            : await service.PostManualAsync(draft);
        Assert.True(result.Success, string.Join(" ", result.Errors));
        return result.Voucher!;
    }
}
