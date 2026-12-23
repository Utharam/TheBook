using System.Globalization;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Data.Tests;

public class TallyXmlImportPlannerTests
{
    [Fact]
    public void Maps_groups_ledgers_types_codes_and_disambiguates_duplicate_display_names()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [
                Group("Capital Account"),
                Group("Current Assets", deemedPositive: true),
                Group("Bank Accounts", parent: "Current Assets"),
                Group("Sales Accounts", revenue: true),
                Group("Purchase Accounts", revenue: true, deemedPositive: true),
                Group("Direct Expenses", revenue: true, deemedPositive: true),
                Group("Indirect Expenses", revenue: true, deemedPositive: true),
                Group("Sales Account - India", parent: "Capital Account"),
            ],
            [
                Ledger("Bank", "Bank Accounts"),
                Ledger("Rent", "Indirect Expenses"),
                Ledger("Rent \r\n", "Indirect Expenses"),
                Ledger("Old Ledger", "Indirect Expenses", deleted: true),
                Ledger("Profit & Loss A/c", null),
            ],
            "INR",
            2);
        var transactions = EmptyTransactions();

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Errors);
        Assert.Equal("Demo Co", plan.TallyCompanyName);
        Assert.Empty(plan.Vouchers);

        var groups = plan.Accounts.Where(a => a.IsGroup).ToList();
        Assert.Equal(8, groups.Count);
        Assert.Equal(
            Enumerable.Range(1, 8).Select(i => $"G{i:D3}"),
            groups.Select(a => a.Code));
        Assert.Equal(8, plan.Summary.GroupCount);

        var capital = Account(plan, "Capital Account");
        Assert.Equal("G001", capital.Code);
        Assert.Equal(AccountType.Equity, capital.Type);
        Assert.True(capital.IsGroup);
        Assert.Null(capital.ParentCode);

        var currentAssets = Account(plan, "Current Assets");
        Assert.Equal("G002", currentAssets.Code);
        Assert.Equal(AccountType.Asset, currentAssets.Type);

        var bankAccounts = Account(plan, "Bank Accounts");
        Assert.Equal("G003", bankAccounts.Code);
        Assert.Equal(AccountType.Asset, bankAccounts.Type);
        Assert.Equal("G002", bankAccounts.ParentCode);

        var salesAccounts = Account(plan, "Sales Accounts");
        Assert.Equal("G004", salesAccounts.Code);
        Assert.Equal(AccountType.Revenue, salesAccounts.Type);

        var purchaseAccounts = Account(plan, "Purchase Accounts");
        Assert.Equal("G005", purchaseAccounts.Code);
        Assert.Equal(AccountType.Expense, purchaseAccounts.Type);

        var directExpenses = Account(plan, "Direct Expenses");
        Assert.Equal("G006", directExpenses.Code);
        Assert.Equal(AccountType.Expense, directExpenses.Type);

        var indirectExpenses = Account(plan, "Indirect Expenses");
        Assert.Equal("G007", indirectExpenses.Code);
        Assert.Equal(AccountType.Expense, indirectExpenses.Type);

        var india = Account(plan, "Sales Account - India");
        Assert.Equal("G008", india.Code);
        Assert.Equal(AccountType.Equity, india.Type);
        Assert.Equal("G001", india.ParentCode);

        var bank = Account(plan, "Bank");
        Assert.Equal("L001", bank.Code);
        Assert.Equal(AccountType.Asset, bank.Type);
        Assert.False(bank.IsGroup);
        Assert.Equal("G003", bank.ParentCode);

        var rent = Account(plan, "Rent");
        Assert.Equal("L002", rent.Code);
        Assert.Equal(AccountType.Expense, rent.Type);
        Assert.Equal("G007", rent.ParentCode);

        var rentDuplicate = Account(plan, "Rent (2)");
        Assert.Equal("L003", rentDuplicate.Code);
        Assert.Equal(AccountType.Expense, rentDuplicate.Type);
        Assert.Equal("G007", rentDuplicate.ParentCode);

        Assert.DoesNotContain(plan.Accounts, a => a.Name == "Old Ledger");
        Assert.DoesNotContain(plan.Accounts, a => a.Name.StartsWith("Profit", StringComparison.Ordinal));
        Assert.Equal(3, plan.Accounts.Count(a => !a.IsGroup));
        Assert.Equal(3, plan.Summary.LedgerCount);
        Assert.Equal(0, plan.Summary.OpeningLineCount);
        Assert.Contains(
            plan.Summary.Notes,
            note => note.Contains("no vouchers", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Maps_accounting_vouchers_preserves_reference_and_skips_non_accounting()
    {
        var masters = VoucherMasters();
        var transactions = new TallyVoucherExport(
            "Other Co",
            [
                Voucher("Payment", "1", "20200405", narration: "  Rent paid  ", reference: "po1",
                    lines: [("Rent", "-100.00"), ("Bank", "100.00")]),
                Voucher("Receipt", "2", "20200406", narration: "   ",
                    lines: [("Bank", "-250.00"), ("Cash", "250.00"), ("Rent", "0.00")]),
                Voucher("Contra", "3", "20200407", reference: "3",
                    lines: [("Bank", "-50.00"), ("Cash", "50.00")]),
                Voucher("Journal", "4", "20200408",
                    lines: [("Rent", "-10.00"), ("Cash", "10.00")]),
                Voucher("Sales", "5", "20200409",
                    lines: [("Debtor A", "-500.00"), ("Sales", "500.00")]),
                Voucher("Purchase", "6", "20200410",
                    lines: [("Purchases", "-300.00"), ("Creditor B", "300.00")]),
                Voucher("Debit Note", "7", "20200411",
                    lines: [("Purchases", "-75.00"), ("Creditor B", "75.00")]),
                Voucher("Credit Note", "8", "20200412",
                    lines: [("Debtor A", "-40.00"), ("Sales", "40.00")]),
                Voucher("Payment", "9", "20200413", optional: true,
                    lines: [("Rent", "-20.00"), ("Bank", "20.00")]),
                Voucher("Sales Order", "10", "20200414",
                    lines: [("Debtor A", "-30.00"), ("Sales", "30.00")]),
                Voucher("Memorandum", "11", "20200415",
                    lines: [("Cash", "-5.00"), ("Bank", "5.00")]),
                Voucher("Reversing Journal", "12", "20200416",
                    lines: [("Cash", "-5.00"), ("Bank", "5.00")]),
                Voucher("Custom", "13", "20200417",
                    lines: [("Cash", "-5.00"), ("Bank", "5.00")]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Errors);
        Assert.Equal("Demo Co", plan.TallyCompanyName);
        Assert.Equal(8, plan.Vouchers.Count);

        var payment = plan.Vouchers[0];
        Assert.Equal(VoucherType.Payment, payment.Type);
        Assert.Equal(new DateOnly(2020, 4, 5), payment.Date);
        Assert.Equal("Rent paid", payment.Narration);
        Assert.Equal("1 / po1", payment.Reference);
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L003", -10000),
                new TallyPlannedVoucherLine("L002", 10000),
            ],
            payment.Lines);

        var receipt = plan.Vouchers[1];
        Assert.Equal(VoucherType.Receipt, receipt.Type);
        Assert.Equal("2", receipt.Reference);
        Assert.Null(receipt.Narration);
        Assert.Equal(
            ["L002", "L001"],
            receipt.Lines.Select(l => l.AccountCode));
        Assert.Equal(
            [-25000L, 25000L],
            receipt.Lines.Select(l => l.AmountMinor));

        Assert.Equal(VoucherType.Contra, plan.Vouchers[2].Type);
        Assert.Equal("3", plan.Vouchers[2].Reference);
        Assert.Equal(VoucherType.Journal, plan.Vouchers[3].Type);

        var sales = plan.Vouchers[4];
        Assert.Equal(VoucherType.Sales, sales.Type);
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L004", -50000),
                new TallyPlannedVoucherLine("L005", 50000),
            ],
            sales.Lines);

        var purchase = plan.Vouchers[5];
        Assert.Equal(VoucherType.Purchase, purchase.Type);
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L007", -30000),
                new TallyPlannedVoucherLine("L006", 30000),
            ],
            purchase.Lines);

        var debitNote = plan.Vouchers[6];
        Assert.Equal(VoucherType.Purchase, debitNote.Type);
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L007", -7500),
                new TallyPlannedVoucherLine("L006", 7500),
            ],
            debitNote.Lines);

        var creditNote = plan.Vouchers[7];
        Assert.Equal(VoucherType.Sales, creditNote.Type);
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L004", -4000),
                new TallyPlannedVoucherLine("L005", 4000),
            ],
            creditNote.Lines);

        Assert.Equal(5, plan.Summary.GroupCount);
        Assert.Equal(7, plan.Summary.LedgerCount);
        Assert.Equal(0, plan.Summary.OpeningLineCount);
        Assert.Equal(0, plan.Summary.OpeningDifferenceMinor);
        Assert.Null(plan.Summary.OpeningDifferenceSide);

        var imported = plan.Summary.ImportedVouchers.ToDictionary(v => v.Type, v => v.Count);
        Assert.Equal(8, plan.Summary.ImportedVouchers.Sum(v => v.Count));
        Assert.Equal(1, imported[VoucherType.Payment]);
        Assert.Equal(1, imported[VoucherType.Receipt]);
        Assert.Equal(1, imported[VoucherType.Contra]);
        Assert.Equal(1, imported[VoucherType.Journal]);
        Assert.Equal(2, imported[VoucherType.Sales]);
        Assert.Equal(2, imported[VoucherType.Purchase]);
        Assert.False(imported.ContainsKey(VoucherType.Opening));
        Assert.Equal(
            [
                VoucherType.Journal,
                VoucherType.Receipt,
                VoucherType.Payment,
                VoucherType.Contra,
                VoucherType.Sales,
                VoucherType.Purchase,
            ],
            plan.Summary.ImportedVouchers.Select(v => v.Type).ToArray());

        var skipped = plan.Summary.SkippedVouchers;
        Assert.Equal(5, skipped.Sum(v => v.Count));
        var optional = Assert.Single(skipped, s => s.TallyType == "Payment");
        Assert.Equal("Optional", optional.Reason);
        Assert.Equal(1, optional.Count);
        var salesOrder = Assert.Single(skipped, s => s.TallyType == "Sales Order");
        Assert.Equal("Non-accounting", salesOrder.Reason);
        Assert.Equal(1, salesOrder.Count);
        Assert.Equal(
            "Non-accounting",
            Assert.Single(skipped, s => s.TallyType == "Memorandum").Reason);
        Assert.Equal(
            "Non-accounting",
            Assert.Single(skipped, s => s.TallyType == "Reversing Journal").Reason);
        var custom = Assert.Single(skipped, s => s.TallyType == "Custom");
        Assert.Equal("Unsupported", custom.Reason);
        Assert.Equal(1, custom.Count);

        Assert.Contains(
            plan.Summary.Notes,
            note => note.Contains("Demo Co", StringComparison.Ordinal) &&
                    note.Contains("Other Co", StringComparison.Ordinal) &&
                    note.Contains("mismatch", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("60.00", DebitCredit.Credit)]
    [InlineData("140.00", DebitCredit.Debit)]
    public void Adds_visible_difference_account_only_when_openings_are_unbalanced(
        string loanOpening, DebitCredit expectedSide)
    {
        var plan = TallyXmlImportPlanner.Plan(
            OpeningMasters(loanOpening), EmptyTransactions(), Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Errors);

        var expectedType = expectedSide == DebitCredit.Debit
            ? AccountType.Asset
            : AccountType.Liability;

        var differenceGroup = Account(plan, "Opening Difference");
        Assert.True(differenceGroup.IsGroup);
        Assert.Equal("G003", differenceGroup.Code);
        Assert.Equal(expectedType, differenceGroup.Type);
        Assert.Null(differenceGroup.ParentCode);

        var differenceLedger = Account(plan, "Difference in Opening Balance");
        Assert.False(differenceLedger.IsGroup);
        Assert.Equal("L003", differenceLedger.Code);
        Assert.Equal(expectedType, differenceLedger.Type);
        Assert.Equal("G003", differenceLedger.ParentCode);

        Assert.Equal(3, plan.OpeningLines.Count);
        Assert.Equal(new TallyPlannedOpeningLine("L001", DebitCredit.Debit, 10000), plan.OpeningLines[0]);
        var loanMinor = (long)(decimal.Parse(loanOpening, CultureInfo.InvariantCulture) * 100m);
        Assert.Equal(new TallyPlannedOpeningLine("L002", DebitCredit.Credit, loanMinor), plan.OpeningLines[1]);
        Assert.Equal(new TallyPlannedOpeningLine("L003", expectedSide, 4000), plan.OpeningLines[2]);

        Assert.Equal(4000, plan.Summary.OpeningDifferenceMinor);
        Assert.Equal(expectedSide, plan.Summary.OpeningDifferenceSide);
        Assert.Equal(3, plan.Summary.GroupCount);
        Assert.Equal(3, plan.Summary.LedgerCount);
        Assert.Equal(3, plan.Summary.OpeningLineCount);
        Assert.Contains(
            plan.Summary.Notes,
            note => note.Contains("Opening Difference", StringComparison.OrdinalIgnoreCase) &&
                    note.Contains("40.00", StringComparison.Ordinal));

        var balanced = TallyXmlImportPlanner.Plan(
            OpeningMasters("100.00"), EmptyTransactions(), Options());
        Assert.False(balanced.HasErrors);
        Assert.Equal(2, balanced.OpeningLines.Count);
        Assert.DoesNotContain(
            balanced.Accounts,
            a => a.Name is "Opening Difference" or "Difference in Opening Balance");
        Assert.Equal(0, balanced.Summary.OpeningDifferenceMinor);
        Assert.Null(balanced.Summary.OpeningDifferenceSide);
        Assert.Equal(2, balanced.Summary.GroupCount);
        Assert.Equal(2, balanced.Summary.LedgerCount);
        Assert.Equal(2, balanced.Summary.OpeningLineCount);
        Assert.DoesNotContain(
            balanced.Summary.Notes,
            note => note.Contains("Opening Difference", StringComparison.OrdinalIgnoreCase));

        var zero = TallyXmlImportPlanner.Plan(
            OpeningMasters(loanOpening: null, cashOpening: null), EmptyTransactions(), Options());
        Assert.False(zero.HasErrors);
        Assert.Empty(zero.OpeningLines);
        Assert.DoesNotContain(
            zero.Accounts,
            a => a.Name is "Opening Difference" or "Difference in Opening Balance");
        Assert.Equal(0, zero.Summary.OpeningLineCount);
        Assert.Equal(0, zero.Summary.OpeningDifferenceMinor);
        Assert.Null(zero.Summary.OpeningDifferenceSide);
        Assert.Equal(2, zero.Summary.GroupCount);
        Assert.Equal(2, zero.Summary.LedgerCount);
    }

    [Fact]
    public void Parses_multicurrency_amount_as_base_currency_minor_units()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [
                Group("Current Assets", deemedPositive: true),
                Group("Indirect Expenses", revenue: true, deemedPositive: true),
            ],
            [
                Ledger("Cash", "Current Assets"),
                Ledger("Rent", "Indirect Expenses"),
                Ledger("Bank", "Current Assets"),
            ],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", "20200405",
                    lines:
                    [
                        ("Rent", "-$594.05 @ ₹ 59.9998/$ = -₹ 35642.88"),
                        ("Cash", "35642.88"),
                    ]),
                Voucher("Receipt", "2", "20200406",
                    lines:
                    [
                        ("Bank", "$10.00 @ ₹ 80/$ = ₹ 800.00"),
                        ("Cash", "-800.00"),
                    ]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Errors);
        Assert.Equal(2, plan.Vouchers.Count);

        var payment = plan.Vouchers[0];
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L002", -3564288),
                new TallyPlannedVoucherLine("L001", 3564288),
            ],
            payment.Lines);

        var receipt = plan.Vouchers[1];
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L003", 80000),
                new TallyPlannedVoucherLine("L001", -80000),
            ],
            receipt.Lines);
    }

    [Fact]
    public void Reports_invalid_supported_vouchers_and_missing_ledgers_as_errors()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [
                Group("Current Assets", deemedPositive: true),
                Group("Indirect Expenses", revenue: true, deemedPositive: true),
            ],
            [
                Ledger("Cash", "Current Assets"),
                Ledger("Rent", "Indirect Expenses"),
                Ledger("Bank", "Current Assets"),
            ],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", "20200405",
                    lines: [("Rent", "-100.00"), ("Ghost", "100.00")]),
                Voucher("Journal", "2", "20200406",
                    lines: [("Rent", "-100.00"), ("Cash", "50.00")]),
                Voucher("Payment", "3", "2020-13-45",
                    lines: [("Rent", "-100.00"), ("Cash", "100.00")]),
                Voucher("Receipt", "4", "20200331",
                    lines: [("Bank", "-100.00"), ("Cash", "100.00")]),
                Voucher("Payment", "5", "20200408",
                    lines: [("Rent", "not-a-number"), ("Cash", "100.00")]),
                Voucher("Journal", "6", "20200409",
                    lines: [("Rent", "-100.00"), ("Cash", "0.00"), ("Bank", "0.00")]),
                Voucher("Journal", "9", "20200410",
                    lines: [("Rent", "-25.00"), ("Cash", "25.00")]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.True(plan.HasErrors);
        Assert.Equal(6, plan.Errors.Count);
        Assert.All(
            plan.Errors,
            error => Assert.Matches(@"^(Payment|Receipt|Journal) #\d+ on [^:]+:", error));

        Assert.Contains(
            plan.Errors,
            e => e.Contains("Payment #1 on 2020-04-05") &&
                 e.Contains("Ghost") &&
                 e.Contains("not found", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            plan.Errors,
            e => e.Contains("Journal #2 on 2020-04-06") &&
                 e.Contains("balance", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            plan.Errors,
            e => e.Contains("Payment #3 on 2020-13-45") &&
                 e.Contains("date", StringComparison.OrdinalIgnoreCase) &&
                 e.Contains("2020-13-45"));
        Assert.Contains(
            plan.Errors,
            e => e.Contains("Receipt #4 on 2020-03-31") &&
                 e.Contains("before", StringComparison.OrdinalIgnoreCase) &&
                 e.Contains("2020-03-31") &&
                 e.Contains("2020-04-01"));
        Assert.Contains(
            plan.Errors,
            e => e.Contains("Payment #5 on 2020-04-08") &&
                 e.Contains("not-a-number") &&
                 e.Contains("Rent"));
        Assert.Contains(
            plan.Errors,
            e => e.Contains("Journal #6 on 2020-04-09") &&
                 e.Contains("two", StringComparison.OrdinalIgnoreCase));

        var valid = Assert.Single(plan.Vouchers);
        Assert.Equal(VoucherType.Journal, valid.Type);
        Assert.Equal("9", valid.Reference);
        Assert.Equal(1, Assert.Single(plan.Summary.ImportedVouchers, v => v.Type == VoucherType.Journal).Count);
    }

    [Fact]
    public void Reports_invalid_options_and_opening_balances_as_errors()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Current Assets", deemedPositive: true)],
            [Ledger("Cash", "Current Assets", "not-money")],
            "INR",
            2);
        var options = new TallyImportOptions("   ", "  ", 5, 13, new DateOnly(2020, 4, 1));

        var plan = TallyXmlImportPlanner.Plan(masters, EmptyTransactions(), options);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e => e.Contains("book name", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e => e.Contains("currency", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e => e.Contains("decimal", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e => e.Contains("fiscal", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            plan.Errors,
            e => e.Contains("Cash") &&
                 e.Contains("opening balance", StringComparison.OrdinalIgnoreCase) &&
                 e.Contains("not-money"));
        Assert.Empty(plan.OpeningLines);
    }

    [Fact]
    public void Suggests_settings_from_earliest_imported_voucher_then_any_voucher_then_fiscal_year()
    {
        var mastersA = new TallyMasterExport("Demo Co", [], [], "INR", 2);
        var transactionsA = new TallyVoucherExport(
            "Other Co",
            [
                Voucher("Payment", "1", "20200301", optional: true,
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
                Voucher("Sales Order", "2", "20200302",
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
                Voucher("Payment", "3", "20200410",
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
                Voucher("Journal", "4", "20200415",
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
            ]);
        var suggestedA = TallyXmlImportPlanner.SuggestOptions(
            mastersA, transactionsA, new DateOnly(2026, 12, 24));

        Assert.Equal("Demo Co", suggestedA.BookName);
        Assert.Equal("INR", suggestedA.Currency);
        Assert.Equal(2, suggestedA.DecimalPlaces);
        Assert.Equal(4, suggestedA.FiscalYearStartMonth);
        Assert.Equal(new DateOnly(2020, 4, 10), suggestedA.BooksStartDate);

        var mastersB = new TallyMasterExport(null, [], [], "INR", null);
        var transactionsB = new TallyVoucherExport(
            "Txn Co",
            [
                Voucher("Payment", "1", "20200305", optional: true,
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
                Voucher("Custom", "2", "20200301",
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
                Voucher("Sales Order", "3", "not-a-date",
                    lines: [("Cash", "-1.00"), ("Bank", "1.00")]),
            ]);
        var suggestedB = TallyXmlImportPlanner.SuggestOptions(
            mastersB, transactionsB, new DateOnly(2026, 12, 24));

        Assert.Equal("Txn Co", suggestedB.BookName);
        Assert.Equal("INR", suggestedB.Currency);
        Assert.Equal(2, suggestedB.DecimalPlaces);
        Assert.Equal(4, suggestedB.FiscalYearStartMonth);
        Assert.Equal(new DateOnly(2020, 3, 1), suggestedB.BooksStartDate);

        var mastersC = new TallyMasterExport(null, [], [], null, null);
        var suggestedC = TallyXmlImportPlanner.SuggestOptions(
            mastersC, EmptyTransactions(), new DateOnly(2026, 12, 24));

        Assert.Equal("Imported Tally Company", suggestedC.BookName);
        Assert.Equal("INR", suggestedC.Currency);
        Assert.Equal(2, suggestedC.DecimalPlaces);
        Assert.Equal(4, suggestedC.FiscalYearStartMonth);
        Assert.Equal(new DateOnly(2026, 4, 1), suggestedC.BooksStartDate);

        var mastersD = new TallyMasterExport("Over There Inc", [], [], "USD", 3);
        var suggestedD = TallyXmlImportPlanner.SuggestOptions(
            mastersD, EmptyTransactions(), new DateOnly(2026, 12, 24));

        Assert.Equal("Over There Inc", suggestedD.BookName);
        Assert.Equal("USD", suggestedD.Currency);
        Assert.Equal(3, suggestedD.DecimalPlaces);
        Assert.Equal(1, suggestedD.FiscalYearStartMonth);
        Assert.Equal(new DateOnly(2026, 1, 1), suggestedD.BooksStartDate);
    }

    [Fact]
    public void Skips_flagged_non_accounting_and_unsupported_vouchers_with_reasons()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Indirect Expenses", revenue: true, deemedPositive: true)],
            [Ledger("Rent", "Indirect Expenses")],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", optional: true),
                Voucher("Payment", "2", isVoid: true),
                Voucher("Payment", "3", deleted: true),
                Voucher("Payment", "4", cancelled: true),
                Voucher("Journal", "5", openingBalance: true),
                Voucher("Sales Order", "6"),
                Voucher("Purchase Order", "7"),
                Voucher("Delivery Note", "8"),
                Voucher("Receipt Note", "9"),
                Voucher("Rejections In", "10"),
                Voucher("Rejections Out", "11"),
                Voucher("Physical Stock", "12"),
                Voucher("Stock Journal", "13"),
                Voucher("Memorandum", "14"),
                Voucher("Reversing Journal", "15"),
                Voucher("Mystery", "16"),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Vouchers);
        Assert.Empty(plan.Summary.ImportedVouchers);
        Assert.Equal(16, plan.Summary.SkippedVouchers.Sum(s => s.Count));

        Assert.Contains(plan.Summary.SkippedVouchers,
            s => s is { TallyType: "Payment", Reason: "Optional", Count: 1 });
        Assert.Contains(plan.Summary.SkippedVouchers,
            s => s is { TallyType: "Payment", Reason: "Void", Count: 1 });
        Assert.Contains(plan.Summary.SkippedVouchers,
            s => s is { TallyType: "Payment", Reason: "Deleted", Count: 1 });
        Assert.Contains(plan.Summary.SkippedVouchers,
            s => s is { TallyType: "Payment", Reason: "Cancelled", Count: 1 });
        Assert.Contains(plan.Summary.SkippedVouchers,
            s => s is { TallyType: "Journal", Reason: "Opening balance", Count: 1 });

        foreach (var typeName in new[]
                 {
                     "Sales Order", "Purchase Order", "Delivery Note", "Receipt Note",
                     "Rejections In", "Rejections Out", "Physical Stock", "Stock Journal",
                     "Memorandum", "Reversing Journal",
                 })
        {
            Assert.Contains(plan.Summary.SkippedVouchers,
                s => s is { Reason: "Non-accounting", Count: 1 } && s.TallyType == typeName);
        }

        Assert.Contains(plan.Summary.SkippedVouchers,
            s => s is { TallyType: "Mystery", Reason: "Unsupported", Count: 1 });
    }

    [Fact]
    public void Orders_groups_topologically_and_reports_missing_parents()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [
                Group("Bank Accounts", parent: "Current Assets"),
                Group("Current Assets", deemedPositive: true),
                Group("Orphan", parent: "Missing Parent"),
            ],
            [
                Ledger("Savings", "Bank Accounts"),
                Ledger("Homeless", "No Such Group"),
            ],
            "INR",
            2);

        var plan = TallyXmlImportPlanner.Plan(masters, EmptyTransactions(), Options());

        Assert.True(plan.HasErrors);
        Assert.Equal(2, plan.Errors.Count);
        Assert.Contains(plan.Errors, e => e.Contains("Orphan") && e.Contains("Missing Parent"));
        Assert.Contains(plan.Errors, e => e.Contains("Homeless") && e.Contains("No Such Group"));

        var currentAssets = Account(plan, "Current Assets");
        Assert.Equal("G001", currentAssets.Code);
        Assert.Equal(AccountType.Asset, currentAssets.Type);

        var bankAccounts = Account(plan, "Bank Accounts");
        Assert.Equal("G002", bankAccounts.Code);
        Assert.Equal("G001", bankAccounts.ParentCode);

        var savings = Account(plan, "Savings");
        Assert.Equal("L001", savings.Code);
        Assert.Equal("G002", savings.ParentCode);

        Assert.DoesNotContain(plan.Accounts, a => a.Name is "Orphan" or "Homeless");
        Assert.Equal(2, plan.Summary.GroupCount);
        Assert.Equal(1, plan.Summary.LedgerCount);
    }

    [Fact]
    public void Reports_group_parent_cycles_as_errors()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Alpha", parent: "Beta"), Group("Beta", parent: "Alpha")],
            [],
            "INR",
            2);

        var plan = TallyXmlImportPlanner.Plan(masters, EmptyTransactions(), Options());

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e => e.Contains("loop", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(plan.Accounts);
    }

    [Fact]
    public void Resolves_voucher_ledgers_by_exact_raw_name_then_normalized_name()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Indirect Expenses", revenue: true, deemedPositive: true)],
            [
                Ledger("Rent", "Indirect Expenses"),
                Ledger("Rent \r\n", "Indirect Expenses"),
                Ledger("Power & Water", "Indirect Expenses"),
            ],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Journal", "1", "20200405",
                    lines: [("Rent \r\n", "-100.00"), ("Power  &   Water", "100.00")]),
                Voucher("Journal", "2", "20200406",
                    lines: [("Rent", "-40.00"), ("Power & Water", "40.00")]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Equal(2, plan.Vouchers.Count);
        Assert.Equal("L002", plan.Vouchers[0].Lines[0].AccountCode);
        Assert.Equal("L003", plan.Vouchers[0].Lines[1].AccountCode);
        Assert.Equal("L001", plan.Vouchers[1].Lines[0].AccountCode);
        Assert.Equal("L003", plan.Vouchers[1].Lines[1].AccountCode);
    }

    [Fact]
    public void Reports_error_when_masters_export_has_no_usable_ledgers()
    {
        var empty = new TallyMasterExport("Demo Co", [], [], "INR", 2);

        var emptyPlan = TallyXmlImportPlanner.Plan(empty, EmptyTransactions(), Options());

        Assert.True(emptyPlan.HasErrors);
        Assert.Contains(
            emptyPlan.Errors,
            error => error.Contains("masters file contains no Tally ledgers", StringComparison.OrdinalIgnoreCase) &&
                     error.Contains("Tally Masters XML", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(emptyPlan.Accounts);
        Assert.Empty(emptyPlan.Vouchers);

        var unusable = new TallyMasterExport(
            "Demo Co",
            [Group("Indirect Expenses", revenue: true, deemedPositive: true)],
            [
                Ledger("Deleted Rent", "Indirect Expenses", deleted: true),
                Ledger("Profit & Loss A/c", null),
            ],
            "INR",
            2);

        var unusablePlan = TallyXmlImportPlanner.Plan(unusable, EmptyTransactions(), Options());

        Assert.True(unusablePlan.HasErrors);
        Assert.Contains(
            unusablePlan.Errors,
            error => error.Contains("masters file contains no Tally ledgers", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(unusablePlan.Accounts, account => !account.IsGroup);
    }

    [Fact]
    public void Notes_company_mismatch_but_not_for_case_or_whitespace_only_differences()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Current Assets", deemedPositive: true)],
            [Ledger("Cash", "Current Assets")],
            "INR",
            2);

        var different = TallyXmlImportPlanner.Plan(
            masters,
            new TallyVoucherExport("Other Co", []),
            Options());
        Assert.False(different.HasErrors);
        Assert.Contains(
            different.Summary.Notes,
            note => note.Contains("Demo Co", StringComparison.Ordinal) &&
                    note.Contains("Other Co", StringComparison.Ordinal) &&
                    note.Contains("mismatch", StringComparison.OrdinalIgnoreCase));

        var caseOnly = TallyXmlImportPlanner.Plan(
            masters,
            new TallyVoucherExport("  demo co ", []),
            Options());
        Assert.False(caseOnly.HasErrors);
        Assert.DoesNotContain(
            caseOnly.Summary.Notes,
            note => note.Contains("mismatch", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("₹", "INR", 4, "2026-04-01")]
    [InlineData("Rs.", "INR", 4, "2026-04-01")]
    [InlineData("rupees", "INR", 4, "2026-04-01")]
    [InlineData("Indian Rupee", "INR", 4, "2026-04-01")]
    [InlineData("usd", "USD", 1, "2026-01-01")]
    [InlineData("  GBP ", "GBP", 1, "2026-01-01")]
    [InlineData("Eur", "EUR", 1, "2026-01-01")]
    [InlineData("Pound", "INR", 4, "2026-04-01")]
    [InlineData("$", "INR", 4, "2026-04-01")]
    [InlineData("garbage", "INR", 4, "2026-04-01")]
    public void Normalizes_recognized_currency_codes_and_falls_back_to_INR(
        string rawCurrency, string expectedCurrency, int expectedMonth, string expectedStart)
    {
        var masters = new TallyMasterExport("Demo Co", [], [], rawCurrency, 2);

        var suggested = TallyXmlImportPlanner.SuggestOptions(
            masters, EmptyTransactions(), new DateOnly(2026, 12, 24));

        Assert.Equal(expectedCurrency, suggested.Currency);
        Assert.Equal(expectedMonth, suggested.FiscalYearStartMonth);
        Assert.Equal(
            DateOnly.ParseExact(expectedStart, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            suggested.BooksStartDate);
    }

    [Fact]
    public void Drops_zero_amount_lines_before_resolving_their_ledgers()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [
                Group("Current Assets", deemedPositive: true),
                Group("Indirect Expenses", revenue: true, deemedPositive: true),
            ],
            [
                Ledger("Cash", "Current Assets"),
                Ledger("Rent", "Indirect Expenses"),
            ],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", "20200405",
                    lines:
                    [
                        ("Missing Zero Ledger", "0.00"),
                        ("", "0.00"),
                        ("Rent", "-100.00"),
                        ("Cash", "100.00"),
                    ]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Errors);
        var voucher = Assert.Single(plan.Vouchers);
        Assert.Equal(
            [
                new TallyPlannedVoucherLine("L002", -10000),
                new TallyPlannedVoucherLine("L001", 10000),
            ],
            voucher.Lines);
    }

    [Fact]
    public void Reports_blank_ledger_name_for_non_zero_line()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Current Assets", deemedPositive: true)],
            [Ledger("Cash", "Current Assets")],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", "20200405",
                    lines: [("", "-10.00"), ("Cash", "10.00")]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.True(plan.HasErrors);
        Assert.Contains(
            plan.Errors,
            error => error.Contains("Payment #1 on 2020-04-05") &&
                     error.Contains("no ledger name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Voucher_diagnostics_use_unknown_date_when_date_is_missing()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Current Assets", deemedPositive: true)],
            [Ledger("Cash", "Current Assets")],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", date: null,
                    lines: [("Ghost", "-10.00"), ("Cash", "10.00")]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.True(plan.HasErrors);
        Assert.Contains(
            plan.Errors,
            error => error.Contains("Payment #1 on unknown date") &&
                     error.Contains("invalid date", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Skips_unused_profit_and_loss_placeholder_when_only_skipped_vouchers_reference_it()
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Indirect Expenses", revenue: true, deemedPositive: true)],
            [
                Ledger("Rent", "Indirect Expenses"),
                Ledger("Profit & Loss A/c", null),
            ],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Sales Order", "1", "20200405",
                    lines: [("Profit & Loss A/c", "-10.00"), ("Rent", "10.00")]),
                Voucher("Custom", "2", "20200406",
                    lines: [("Profit & Loss A/c", "-10.00"), ("Rent", "10.00")]),
                Voucher("Payment", "3", "20200407", optional: true,
                    lines: [("Profit & Loss A/c", "-10.00"), ("Rent", "10.00")]),
            ]);

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, Options());

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Errors);
        Assert.Single(plan.Accounts, a => a.Name == "Rent");
        Assert.DoesNotContain(plan.Accounts, a => a.Name.StartsWith("Profit", StringComparison.Ordinal));
        Assert.Equal(3, plan.Summary.SkippedVouchers.Sum(skipped => skipped.Count));

        var supported = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "4", "20200408",
                    lines: [("Profit & Loss A/c", "-10.00"), ("Rent", "10.00")]),
            ]);

        var supportedPlan = TallyXmlImportPlanner.Plan(masters, supported, Options());

        Assert.True(supportedPlan.HasErrors);
        Assert.Contains(
            supportedPlan.Errors,
            error => error.Contains("Profit & Loss A/c") &&
                     error.Contains("parent group is missing", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(1899, 12, 31)]
    public void Rejects_books_start_date_before_1900(int year, int month, int day)
    {
        var masters = new TallyMasterExport(
            "Demo Co",
            [Group("Current Assets", deemedPositive: true)],
            [
                Ledger("Cash", "Current Assets", "-100.00"),
                Ledger("Bank", "Current Assets"),
            ],
            "INR",
            2);
        var transactions = new TallyVoucherExport(
            null,
            [
                Voucher("Payment", "1", "00010101",
                    lines: [("Cash", "-100.00"), ("Bank", "100.00")]),
            ]);
        var options = new TallyImportOptions(
            "Imported Co", "INR", 2, 4, new DateOnly(year, month, day));

        var plan = TallyXmlImportPlanner.Plan(masters, transactions, options);

        Assert.True(plan.HasErrors);
        Assert.Contains(
            plan.Errors,
            error => error.Contains("Books start date", StringComparison.OrdinalIgnoreCase) &&
                     error.Contains("1900-01-01", StringComparison.Ordinal));

        var accepted = TallyXmlImportPlanner.Plan(
            masters,
            new TallyVoucherExport(
                null,
                [
                    Voucher("Payment", "2", "19000102",
                        lines: [("Cash", "-100.00"), ("Bank", "100.00")]),
                ]),
            Options(booksStart: new DateOnly(1900, 1, 1)));

        Assert.False(accepted.HasErrors);
        Assert.Empty(accepted.Errors);
    }

    private static TallyPlannedAccount Account(TallyImportPlan plan, string name) =>
        Assert.Single(plan.Accounts, a => a.Name == name);

    private static TallyGroupRecord Group(
        string name,
        string? parent = null,
        bool revenue = false,
        bool deemedPositive = false,
        bool deleted = false) =>
        new(name, parent, revenue, deemedPositive, deleted);

    private static TallyLedgerRecord Ledger(
        string name,
        string? parent,
        string? opening = null,
        bool deleted = false) =>
        new(name, parent, opening, deleted);

    private static TallyVoucherRecord Voucher(
        string type,
        string number,
        string? date = "20200401",
        string? narration = null,
        string? reference = null,
        bool optional = false,
        bool isVoid = false,
        bool deleted = false,
        bool cancelled = false,
        bool openingBalance = false,
        (string Ledger, string? Amount)[]? lines = null) =>
        new(
            type,
            number,
            date,
            narration,
            reference,
            optional,
            isVoid,
            deleted,
            cancelled,
            openingBalance,
            (lines ?? []).Select(l => new TallyLedgerLineRecord(l.Ledger, l.Amount)).ToList());

    private static TallyVoucherExport EmptyTransactions() => new(null, []);

    private static TallyImportOptions Options(
        string bookName = "Imported Co",
        string currency = "INR",
        int decimals = 2,
        int fiscalMonth = 4,
        DateOnly? booksStart = null) =>
        new(bookName, currency, decimals, fiscalMonth, booksStart ?? new DateOnly(2020, 4, 1));

    private static TallyMasterExport OpeningMasters(string? loanOpening, string? cashOpening = "-100.00") =>
        new(
            "Demo Co",
            [
                Group("Current Assets", deemedPositive: true),
                Group("Current Liabilities"),
            ],
            [
                Ledger("Cash", "Current Assets", cashOpening),
                Ledger("Loan", "Current Liabilities", loanOpening),
            ],
            "INR",
            2);

    private static TallyMasterExport VoucherMasters() =>
        new(
            "Demo Co",
            [
                Group("Current Assets", deemedPositive: true),
                Group("Current Liabilities"),
                Group("Sales Accounts", revenue: true),
                Group("Purchase Accounts", revenue: true, deemedPositive: true),
                Group("Indirect Expenses", revenue: true, deemedPositive: true),
            ],
            [
                Ledger("Cash", "Current Assets"),
                Ledger("Bank", "Current Assets"),
                Ledger("Rent", "Indirect Expenses"),
                Ledger("Debtor A", "Current Assets"),
                Ledger("Sales", "Sales Accounts"),
                Ledger("Creditor B", "Current Liabilities"),
                Ledger("Purchases", "Purchase Accounts"),
            ],
            "INR",
            2);
}
