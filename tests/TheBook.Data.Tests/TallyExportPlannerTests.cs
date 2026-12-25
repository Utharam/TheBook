using Dapper;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Data.Tests;

public sealed class TallyExportPlannerTests : BookTest
{
    [Fact]
    public async Task Maps_standard_custom_and_transparent_groups_and_ledgers()
    {
        var settings = new BookSettings("Demo Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var currentAssets = await AddGroupAsync(session, "1100", "Current Assets", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1110", "Bank", AccountType.Asset, currentAssets.Id);
        var bankAccounts = await AddGroupAsync(session, "1200", "Bank Accounts", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1210", "HDFC Bank", AccountType.Asset, bankAccounts.Id);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);
        var expenses = await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);
        var directExpenses = await AddGroupAsync(session, "5100", "Direct Expenses", AccountType.Expense, expenses.Id);
        await AddLedgerAsync(session, "5110", "Rent", AccountType.Expense, directExpenses.Id);
        var officeCosts = await AddGroupAsync(session, "5200", "Office Costs", AccountType.Expense, expenses.Id);
        await AddLedgerAsync(session, "5210", "Stationery", AccountType.Expense, officeCosts.Id);
        var printing = await AddGroupAsync(session, "5250", "Printing", AccountType.Expense, officeCosts.Id);
        await AddLedgerAsync(session, "5251", "Printer Paper", AccountType.Expense, printing.Id);

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        Assert.Equal("Demo Books", plan.BookName);
        Assert.Equal("INR", plan.Currency);
        Assert.Equal(2, plan.DecimalPlaces);
        Assert.Equal(new DateOnly(2026, 4, 1), plan.BooksStartDate);
        Assert.Equal(4, plan.FiscalYearStartMonth);

        Assert.DoesNotContain(plan.Mappings, m => m.BookName is "Assets" or "Revenue" or "Expenses");
        Assert.DoesNotContain(plan.Mappings, m => m.IsGroup && m.AccountCode is "1" or "4" or "5");
        Assert.Equal(12, plan.Mappings.Count);

        var standardRows = plan.Mappings
            .Where(m => m.Kind == TallyMappingKind.StandardGroup)
            .OrderBy(m => m.AccountCode, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            ["Current Assets", "Bank Accounts", "Direct Expenses"],
            standardRows.Select(m => m.TallyName));
        Assert.All(standardRows, row =>
        {
            Assert.True(row.IsGroup);
            Assert.Null(row.TallyParent);
            Assert.Equal(row.BookName, row.TallyName);
        });

        var officeRow = Assert.Single(plan.Mappings, m => m.BookName == "Office Costs");
        Assert.Equal(TallyMappingKind.CustomGroup, officeRow.Kind);
        Assert.True(officeRow.IsGroup);
        Assert.Equal("Office Costs", officeRow.TallyName);
        Assert.Equal("Indirect Expenses", officeRow.TallyParent);

        Assert.Equal(
            [
                new TallyExportGroup("Office Costs", "Indirect Expenses"),
                new TallyExportGroup("Printing", "Office Costs"),
            ],
            plan.CustomGroups);
        Assert.DoesNotContain(plan.CustomGroups, g => standardRows.Any(s => s.TallyName == g.Name));

        var expectedParents = new Dictionary<string, string>
        {
            ["Cash"] = "Cash-in-Hand",
            ["Bank"] = "Current Assets",
            ["HDFC Bank"] = "Bank Accounts",
            ["Sales"] = "Sales Accounts",
            ["Rent"] = "Direct Expenses",
            ["Stationery"] = "Office Costs",
            ["Printer Paper"] = "Printing",
        };
        Assert.Equal(expectedParents.Count, plan.Ledgers.Count);
        foreach (var pair in expectedParents)
        {
            var ledger = Assert.Single(plan.Ledgers, l => l.Name == pair.Key);
            Assert.Equal(pair.Value, ledger.ParentGroupName);
            Assert.Equal(0, ledger.OpeningMinor);

            var mapping = Assert.Single(plan.Mappings, m => m.Kind == TallyMappingKind.Ledger && m.BookName == pair.Key);
            Assert.False(mapping.IsGroup);
            Assert.Equal(pair.Key, mapping.TallyName);
            Assert.Equal(pair.Value, mapping.TallyParent);
        }

        Assert.Equal(2, plan.Summary.CustomGroupCount);
        Assert.Equal(6, plan.Summary.StandardGroupCount);
        Assert.Equal(7, plan.Summary.LedgerCount);
        Assert.Equal(0, plan.Summary.OpeningLedgerCount);
        Assert.Equal(0, plan.Summary.OpeningDebitMinor);
        Assert.Equal(0, plan.Summary.OpeningCreditMinor);
        Assert.Empty(plan.Summary.VoucherCounts);
        Assert.Empty(plan.Warnings);
    }

    [Fact]
    public async Task Hint_order_handles_overlaps_and_fallbacks()
    {
        var settings = new BookSettings("Hint Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var liabilities = await AddGroupAsync(session, "2", "Liabilities", AccountType.Liability);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var expenses = await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);

        var cases = new (string Name, AccountType Type, Guid ParentId, string Expected)[]
        {
            ("Fixed Deposit", AccountType.Asset, assets.Id, "Deposits (Asset)"),
            ("Cash Deposit", AccountType.Asset, assets.Id, "Deposits (Asset)"),
            ("Fixed Assets", AccountType.Asset, assets.Id, "Fixed Assets"),
            ("Direct Sales", AccountType.Revenue, revenue.Id, "Sales Accounts"),
            ("Direct Purchase", AccountType.Expense, expenses.Id, "Purchase Accounts"),
            ("Secured Loan", AccountType.Liability, liabilities.Id, "Secured Loans"),
            ("Creditors", AccountType.Liability, liabilities.Id, "Sundry Creditors"),
            ("GST Payable", AccountType.Liability, liabilities.Id, "Duties & Taxes"),
            ("Reserves", AccountType.Equity, equity.Id, "Reserves & Surplus"),
            ("Other Income", AccountType.Revenue, revenue.Id, "Indirect Incomes"),
            ("Misc Expense", AccountType.Expense, expenses.Id, "Indirect Expenses"),
            ("Other Asset", AccountType.Asset, assets.Id, "Current Assets"),
            ("Other Liability", AccountType.Liability, liabilities.Id, "Current Liabilities"),
        };

        var code = 1000;
        foreach (var item in cases)
        {
            await AddLedgerAsync(session, (code++).ToString(), item.Name, item.Type, item.ParentId);
        }

        var plan = await TallyExportPlanner.BuildAsync(session);

        foreach (var item in cases)
        {
            var ledger = Assert.Single(plan.Ledgers, l => l.Name == item.Name);
            Assert.Equal(item.Expected, ledger.ParentGroupName);

            var mapping = Assert.Single(plan.Mappings, m => m.Kind == TallyMappingKind.Ledger && m.BookName == item.Name);
            Assert.Equal(item.Expected, mapping.TallyParent);
        }

        // The ledger named exactly like a standard Tally group is still mapped for the
        // preview, but name validation flags the collision.
        var error = Assert.Single(plan.Errors);
        Assert.Contains("Fixed Assets", error);
        Assert.Contains("standard group", error);
        Assert.Equal(cases.Length, plan.Summary.LedgerCount);
        Assert.Equal(12, plan.Summary.StandardGroupCount);
        Assert.Empty(plan.CustomGroups);
        Assert.Empty(plan.Warnings);
    }

    [Fact]
    public async Task Splits_opening_balances_from_transactions_and_keeps_reversals()
    {
        var settings = new BookSettings("Opening Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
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
        var journal = await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "  Sale entry  ",
            "  INV-7  ",
            (cash.Id, -10000),
            (sales.Id, 10000));
        var reversal = await new PostingService(session).ReverseAsync(
            journal.Id, new DateOnly(2026, 4, 3), "  Reversed  ");
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        Assert.Equal(-50000, Assert.Single(plan.Ledgers, l => l.Name == "Cash").OpeningMinor);
        Assert.Equal(50000, Assert.Single(plan.Ledgers, l => l.Name == "Capital").OpeningMinor);
        Assert.Equal(0, Assert.Single(plan.Ledgers, l => l.Name == "Sales").OpeningMinor);
        Assert.Equal(3, plan.Summary.LedgerCount);
        Assert.Equal(2, plan.Summary.OpeningLedgerCount);
        Assert.Equal(50000, plan.Summary.OpeningDebitMinor);
        Assert.Equal(50000, plan.Summary.OpeningCreditMinor);

        Assert.Equal(2, plan.Vouchers.Count);
        Assert.DoesNotContain(plan.Vouchers, v => v.Type == VoucherType.Opening);
        Assert.DoesNotContain(plan.Vouchers, v => v.Number == opening.Number);
        Assert.Equal(
            [journal.Number, reversal.Voucher!.Number],
            plan.Vouchers.Select(v => v.Number));

        var exportedJournal = plan.Vouchers[0];
        Assert.Equal(VoucherType.Journal, exportedJournal.Type);
        Assert.Equal(new DateOnly(2026, 4, 2), exportedJournal.Date);
        Assert.Equal("Sale entry", exportedJournal.Narration);
        Assert.Equal("INV-7", exportedJournal.Reference);
        Assert.Equal(
            [new TallyExportLine("Cash", -10000), new TallyExportLine("Sales", 10000)],
            exportedJournal.Lines);

        var exportedReversal = plan.Vouchers[1];
        Assert.Equal(VoucherType.Journal, exportedReversal.Type);
        Assert.Equal(new DateOnly(2026, 4, 3), exportedReversal.Date);
        Assert.Equal("Reversed", exportedReversal.Narration);
        Assert.Equal("INV-7", exportedReversal.Reference);
        Assert.Equal(
            [new TallyExportLine("Cash", 10000), new TallyExportLine("Sales", -10000)],
            exportedReversal.Lines);

        var count = Assert.Single(plan.Summary.VoucherCounts);
        Assert.Equal(new TallyVoucherCount(VoucherType.Journal, 2), count);
        Assert.DoesNotContain(plan.Notes, n => n.Contains("multiple fiscal years", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Aggregates_duplicate_ledger_lines_drops_zero_and_orders_vouchers()
    {
        var settings = new BookSettings("Aggregate Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var clearing = await AddLedgerAsync(session, "1010", "Clearing", AccountType.Asset, assets.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);

        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0002",
            new DateOnly(2026, 4, 2),
            [(cash.Id, -6000), (cash.Id, -4000), (sales.Id, 10000), (clearing.Id, 2000), (clearing.Id, -2000)],
            narration: "  Aggregated  ",
            reference: "   ");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            [(cash.Id, -1000), (sales.Id, 1000)],
            narration: "Same date first",
            reference: " INV-1 ");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0009",
            new DateOnly(2026, 4, 1),
            [(cash.Id, -500), (sales.Id, 500)],
            narration: "Earlier",
            reference: "REF-9");

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        Assert.Equal(
            ["JV-2026-0009", "JV-2026-0001", "JV-2026-0002"],
            plan.Vouchers.Select(v => v.Number));

        var aggregated = plan.Vouchers[2];
        Assert.Equal("Aggregated", aggregated.Narration);
        Assert.Null(aggregated.Reference);
        Assert.Equal(
            [new TallyExportLine("Cash", -10000), new TallyExportLine("Sales", 10000)],
            aggregated.Lines);
        Assert.Equal("INV-1", plan.Vouchers[1].Reference);

        Assert.All(plan.Ledgers, l => Assert.Equal(0, l.OpeningMinor));
        Assert.Equal(0, plan.Summary.OpeningLedgerCount);
        Assert.Equal(new TallyVoucherCount(VoucherType.Journal, 3), Assert.Single(plan.Summary.VoucherCounts));
    }

    [Fact]
    public async Task Reports_validation_errors_for_names_and_unbalanced_or_missing_items()
    {
        var settings = new BookSettings("Broken Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var expenses = await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);

        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1001", " cash ", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1002", "   ", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1003", "Bad\u0001Name", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1004", "Cash-in-Hand", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1005", "Office Costs", AccountType.Expense, expenses.Id);
        var capital = await AddLedgerAsync(session, "3000", "Capital", AccountType.Equity, equity.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);

        var incompatibleStandard = await AddGroupAsync(session, "2000", "Bank Accounts", AccountType.Expense, expenses.Id);
        await AddLedgerAsync(session, "5000", "Savings", AccountType.Expense, incompatibleStandard.Id);
        await AddGroupAsync(session, "2100", "Office Costs", AccountType.Expense, expenses.Id);
        await AddGroupAsync(session, "2101", "Office Costs", AccountType.Expense, expenses.Id);
        await AddGroupAsync(session, "2200", "Direct Expenses", AccountType.Expense, expenses.Id);
        await AddGroupAsync(session, "2201", " direct  expenses ", AccountType.Expense, expenses.Id);

        await InsertVoucherAsync(
            session,
            VoucherType.Opening,
            "OP-2026-0001",
            new DateOnly(2026, 3, 31),
            [(cash.Id, -50000), (capital.Id, 40000)],
            narration: "Opening");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0999",
            new DateOnly(2026, 4, 2),
            [(cash.Id, -1000), (sales.Id, 900)]);
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0998",
            new DateOnly(2026, 4, 3),
            [(cash.Id, -1000), (assets.Id, 1000)]);
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0996",
            new DateOnly(2026, 4, 4),
            [(cash.Id, -1000), (cash.Id, 1000)]);
        await session.Connection.ExecuteAsync("PRAGMA foreign_keys = OFF;");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0997",
            new DateOnly(2026, 4, 5),
            [(cash.Id, -1000), (Guid.NewGuid(), 1000)]);
        await session.Connection.ExecuteAsync("PRAGMA foreign_keys = ON;");

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e => e.Contains("must not be blank", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e => e.Contains("control characters", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Duplicate ledger name", StringComparison.OrdinalIgnoreCase) &&
            e.Contains("cash", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Cash-in-Hand", StringComparison.OrdinalIgnoreCase) &&
            e.Contains("standard group", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Bank Accounts", StringComparison.OrdinalIgnoreCase) &&
            e.Contains("Expense", StringComparison.Ordinal) &&
            e.Contains("Asset", StringComparison.Ordinal));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Duplicate custom group name", StringComparison.OrdinalIgnoreCase) &&
            e.Contains("Office Costs", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Custom group 'Office Costs'", StringComparison.Ordinal) &&
            e.Contains("collides with ledger", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Duplicate standard group mapping", StringComparison.OrdinalIgnoreCase) &&
            e.Contains("Direct Expenses", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e => e.Contains("Opening balances do not balance", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("JV-2026-0999", StringComparison.Ordinal) &&
            e.Contains("do not balance", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("JV-2026-0998", StringComparison.Ordinal) &&
            e.Contains("group account", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("JV-2026-0996", StringComparison.Ordinal) &&
            e.Contains("at least two", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("JV-2026-0997", StringComparison.Ordinal) &&
            e.Contains("unknown account", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Emits_currency_decimal_multiyear_and_inactive_notes()
    {
        var settings = new BookSettings("World Books", "USD", 3, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        await AddLedgerAsync(session, "1010", "Bank", AccountType.Asset, assets.Id, isActive: false);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);

        await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "First year",
            null,
            (cash.Id, -1000),
            (sales.Id, 1000));
        await PostAsync(
            session,
            VoucherType.Journal,
            new DateOnly(2027, 4, 2),
            "Second year",
            null,
            (cash.Id, -2000),
            (sales.Id, 2000));

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        var warning = Assert.Single(plan.Warnings);
        Assert.Contains("USD", warning);
        Assert.Contains("3", warning);
        Assert.Contains("decimal", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("currency", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(plan.Notes, n =>
            n.Contains("multiple fiscal years", StringComparison.OrdinalIgnoreCase) &&
            n.Contains("Change Period", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Notes, n =>
            n.Contains("fresh Tally company", StringComparison.OrdinalIgnoreCase) &&
            n.Contains("2026-04-01", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n =>
            n.Contains("Inactive accounts are still exported", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Notes, n =>
            n.Contains("inventory", StringComparison.OrdinalIgnoreCase) &&
            n.Contains("not present", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(3, plan.Ledgers.Count);
        Assert.Equal("Bank Accounts", Assert.Single(plan.Ledgers, l => l.Name == "Bank").ParentGroupName);
        var count = Assert.Single(plan.Summary.VoucherCounts);
        Assert.Equal(VoucherType.Journal, count.Type);
        Assert.Equal(2, count.Count);

        // An INR, 2-decimal, single-fiscal-year book has no currency warning.
        var inrSettings = new BookSettings("Rupee Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var inrSession = await BookSession.CreateAsync(TempBook(), inrSettings);
        var inrAssets = await AddGroupAsync(inrSession, "1", "Assets", AccountType.Asset);
        var inrRevenue = await AddGroupAsync(inrSession, "4", "Revenue", AccountType.Revenue);
        var inrCash = await AddLedgerAsync(inrSession, "1000", "Cash", AccountType.Asset, inrAssets.Id);
        var inrSales = await AddLedgerAsync(inrSession, "4000", "Sales", AccountType.Revenue, inrRevenue.Id);
        await PostAsync(
            inrSession,
            VoucherType.Journal,
            new DateOnly(2026, 4, 2),
            "Single year",
            null,
            (inrCash.Id, -100),
            (inrSales.Id, 100));

        var inrPlan = await TallyExportPlanner.BuildAsync(inrSession);

        Assert.False(inrPlan.HasErrors, string.Join(Environment.NewLine, inrPlan.Errors));
        Assert.Empty(inrPlan.Warnings);
        Assert.DoesNotContain(inrPlan.Notes, n => n.Contains("multiple fiscal years", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Empty_book_builds_plan_without_errors()
    {
        var settings = new BookSettings("Empty Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        Assert.Empty(plan.Mappings);
        Assert.Empty(plan.CustomGroups);
        Assert.Empty(plan.Ledgers);
        Assert.Empty(plan.Vouchers);
        Assert.Empty(plan.Warnings);
        Assert.Empty(plan.Summary.VoucherCounts);
        Assert.Equal(0, plan.Summary.CustomGroupCount);
        Assert.Equal(0, plan.Summary.StandardGroupCount);
        Assert.Equal(0, plan.Summary.LedgerCount);
        Assert.Equal(0, plan.Summary.OpeningLedgerCount);
        Assert.Contains(plan.Notes, n => n.Contains("fresh Tally company", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Reversed_opening_voucher_exports_as_journal_and_preserves_closing_balances()
    {
        var settings = new BookSettings("Reversed Opening Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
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
        Assert.Equal(VoucherType.Opening, reversal.Voucher!.Type);
        Assert.True(reversal.Voucher.IsReversal);
        Assert.Equal("REV-2026-0001", reversal.Voucher.Number);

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
        Assert.Equal(-120000, Assert.Single(plan.Ledgers, l => l.Name == "Cash").OpeningMinor);
        Assert.Equal(120000, Assert.Single(plan.Ledgers, l => l.Name == "Capital").OpeningMinor);
        Assert.Equal(0, Assert.Single(plan.Ledgers, l => l.Name == "Sales").OpeningMinor);
        Assert.Equal(2, plan.Summary.OpeningLedgerCount);
        Assert.Equal(120000, plan.Summary.OpeningDebitMinor);
        Assert.Equal(120000, plan.Summary.OpeningCreditMinor);

        Assert.Equal(2, plan.Vouchers.Count);
        Assert.DoesNotContain(plan.Vouchers, v => v.Number == replacement.Number);
        var exportedReversal = plan.Vouchers[0];
        Assert.Equal(reversal.Voucher.Number, exportedReversal.Number);
        Assert.Equal(VoucherType.Journal, exportedReversal.Type);
        Assert.Equal(new DateOnly(2026, 4, 1), exportedReversal.Date);
        Assert.Equal(
            [new TallyExportLine("Cash", 50000), new TallyExportLine("Capital", -50000)],
            exportedReversal.Lines);

        var exportedJournal = plan.Vouchers[1];
        Assert.Equal(journal.Number, exportedJournal.Number);
        Assert.Equal(VoucherType.Journal, exportedJournal.Type);
        Assert.Equal(new DateOnly(2026, 4, 2), exportedJournal.Date);
        Assert.Equal(
            [new TallyExportLine("Cash", -1000), new TallyExportLine("Sales", 1000)],
            exportedJournal.Lines);
        Assert.Equal(
            new TallyVoucherCount(VoucherType.Journal, 2),
            Assert.Single(plan.Summary.VoucherCounts));

        long ExportedClosing(string ledgerName)
        {
            var openingMinor = Assert.Single(plan.Ledgers, l => l.Name == ledgerName).OpeningMinor;
            return openingMinor + plan.Vouchers
                .SelectMany(v => v.Lines)
                .Where(line => line.LedgerName == ledgerName)
                .Sum(line => line.AmountMinor);
        }

        Assert.Equal(-71000, ExportedClosing("Cash"));
        Assert.Equal(70000, ExportedClosing("Capital"));
        Assert.Equal(1000, ExportedClosing("Sales"));
    }

    [Fact]
    public async Task Corrupt_opening_lines_do_not_create_a_spurious_imbalance_error()
    {
        var settings = new BookSettings("Corrupt Opening Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var capital = await AddLedgerAsync(session, "3000", "Capital", AccountType.Equity, equity.Id);
        var badName = await AddLedgerAsync(session, "1003", "Bad\u0001Name", AccountType.Asset, assets.Id);

        await session.Connection.ExecuteAsync("PRAGMA foreign_keys = OFF;");
        try
        {
            await InsertVoucherAsync(
                session,
                VoucherType.Opening,
                "OP-2026-0001",
                new DateOnly(2026, 3, 31),
                [
                    (cash.Id, -5000),
                    (capital.Id, 5000),
                    (assets.Id, 1000),
                    (badName.Id, 700),
                    (Guid.NewGuid(), 300),
                ],
                narration: "Corrupt opening");
        }
        finally
        {
            await session.Connection.ExecuteAsync("PRAGMA foreign_keys = ON;");
        }

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e =>
            e.Contains("group account", StringComparison.OrdinalIgnoreCase) &&
            e.Contains("Assets", StringComparison.Ordinal));
        Assert.Contains(plan.Errors, e =>
            e.Contains("references unknown account", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e => e.Contains("control characters", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(plan.Errors, e =>
            e.Contains("Opening balances do not balance", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(-5000, Assert.Single(plan.Ledgers, l => l.Name == "Cash").OpeningMinor);
        Assert.Equal(5000, Assert.Single(plan.Ledgers, l => l.Name == "Capital").OpeningMinor);
        Assert.Equal(2, plan.Summary.OpeningLedgerCount);
        Assert.Equal(5000, plan.Summary.OpeningDebitMinor);
        Assert.Equal(5000, plan.Summary.OpeningCreditMinor);
    }

    [Fact]
    public async Task Control_characters_in_voucher_fields_are_planner_errors_before_writing()
    {
        var settings = new BookSettings("Control Char Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var revenue = await AddGroupAsync(session, "4", "Revenue", AccountType.Revenue);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var sales = await AddLedgerAsync(session, "4000", "Sales", AccountType.Revenue, revenue.Id);

        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            [(cash.Id, -1000), (sales.Id, 1000)],
            narration: "Valid",
            reference: "R-1");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0002",
            new DateOnly(2026, 4, 3),
            [(cash.Id, -1000), (sales.Id, 1000)],
            narration: "Bad\u0001Narration",
            reference: "R-2");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV-2026-0003",
            new DateOnly(2026, 4, 4),
            [(cash.Id, -1000), (sales.Id, 1000)],
            narration: "Valid",
            reference: "Bad\u0002Reference");
        await InsertVoucherAsync(
            session,
            VoucherType.Journal,
            "JV\u0003-2026-0004",
            new DateOnly(2026, 4, 5),
            [(cash.Id, -1000), (sales.Id, 1000)],
            narration: "Valid",
            reference: "R-4");

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e =>
            e.Contains("narration contains control characters", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("reference contains control characters", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("voucher number contains control characters", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("JV-2026-0001", Assert.Single(plan.Vouchers).Number);

        var folder = TempDirectory();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TallyExportXmlWriter.WriteAsync(plan, folder));
        Assert.Contains("has errors", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }

    [Fact]
    public async Task Custom_groups_are_emitted_parent_first_when_child_code_sorts_first()
    {
        var settings = new BookSettings("Order Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        await AddGroupAsync(session, "5", "Expenses", AccountType.Expense);
        var officeCosts = await AddGroupAsync(session, "6200", "Office Costs", AccountType.Expense, null);
        var printing = await AddGroupAsync(session, "6100", "Printing", AccountType.Expense, officeCosts.Id);
        await AddGroupAsync(session, "6001", "Sundry Printing", AccountType.Expense, printing.Id);
        await AddLedgerAsync(session, "6002", "Paper", AccountType.Expense, printing.Id);

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));
        Assert.Equal(
            [
                new TallyExportGroup("Office Costs", "Indirect Expenses"),
                new TallyExportGroup("Printing", "Office Costs"),
                new TallyExportGroup("Sundry Printing", "Printing"),
            ],
            plan.CustomGroups);
        Assert.Equal("Printing", Assert.Single(plan.Ledgers, l => l.Name == "Paper").ParentGroupName);
    }

    [Fact]
    public async Task Group_parent_cycle_is_reported_without_hanging()
    {
        var settings = new BookSettings("Cycle Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var first = await AddGroupAsync(session, "6100", "Loop A", AccountType.Expense);
        var second = await AddGroupAsync(session, "6200", "Loop B", AccountType.Expense);
        var repository = new AccountRepository(session);
        await repository.UpdateAsync(first with { ParentId = second.Id });
        await repository.UpdateAsync(second with { ParentId = first.Id });

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e =>
            e.Contains("parent chain loops", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Missing_and_non_group_parents_are_reported_for_groups_and_ledgers()
    {
        var settings = new BookSettings("Bad Parent Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var parentLedger = await AddLedgerAsync(session, "1000", "Parent Ledger", AccountType.Asset, assets.Id);
        await AddGroupAsync(session, "6000", "Bad Group Parent", AccountType.Expense, parentLedger.Id);
        await AddLedgerAsync(session, "1001", "Bad Ledger Parent", AccountType.Asset, parentLedger.Id);

        await session.Connection.ExecuteAsync("PRAGMA foreign_keys = OFF;");
        try
        {
            await AddGroupAsync(
                session, "6001", "Missing Parent Group", AccountType.Expense, Guid.NewGuid());
            await AddLedgerAsync(
                session, "1002", "Missing Parent Ledger", AccountType.Asset, Guid.NewGuid());
        }
        finally
        {
            await session.Connection.ExecuteAsync("PRAGMA foreign_keys = ON;");
        }

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e =>
            e.Contains("Group 'Bad Group Parent'", StringComparison.Ordinal) &&
            e.Contains("Parent Ledger", StringComparison.Ordinal) &&
            e.Contains("is not a group", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Ledger 'Bad Ledger Parent'", StringComparison.Ordinal) &&
            e.Contains("Parent Ledger", StringComparison.Ordinal) &&
            e.Contains("is not a group", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Group 'Missing Parent Group'", StringComparison.Ordinal) &&
            e.Contains("was not found", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(plan.Errors, e =>
            e.Contains("Ledger 'Missing Parent Ledger'", StringComparison.Ordinal) &&
            e.Contains("was not found", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Non_reversal_opening_voucher_in_range_is_an_error()
    {
        var settings = new BookSettings("Opening Range Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await AddGroupAsync(session, "1", "Assets", AccountType.Asset);
        var equity = await AddGroupAsync(session, "3", "Equity", AccountType.Equity);
        var cash = await AddLedgerAsync(session, "1000", "Cash", AccountType.Asset, assets.Id);
        var capital = await AddLedgerAsync(session, "3000", "Capital", AccountType.Equity, equity.Id);

        await InsertVoucherAsync(
            session,
            VoucherType.Opening,
            "OP-2026-0001",
            new DateOnly(2026, 4, 2),
            [(cash.Id, -5000), (capital.Id, 5000)],
            narration: "Opening in range");

        var plan = await TallyExportPlanner.BuildAsync(session);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Errors, e =>
            e.Contains("OP-2026-0001", StringComparison.Ordinal) &&
            e.Contains("Opening voucher cannot be exported", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(plan.Vouchers);
        Assert.Empty(plan.Summary.VoucherCounts);
    }

    private static async Task<Account> AddAccountAsync(
        BookSession session,
        string code,
        string name,
        AccountType type,
        bool isGroup,
        Guid? parentId,
        bool isActive)
    {
        var account = new Account(
            Guid.NewGuid(), parentId, code, name, type, isGroup, isActive, null);
        return await new AccountRepository(session).InsertAsync(account);
    }

    private static Task<Account> AddGroupAsync(
        BookSession session,
        string code,
        string name,
        AccountType type,
        Guid? parentId = null,
        bool isActive = true) =>
        AddAccountAsync(session, code, name, type, true, parentId, isActive);

    private static Task<Account> AddLedgerAsync(
        BookSession session,
        string code,
        string name,
        AccountType type,
        Guid? parentId = null,
        bool isActive = true) =>
        AddAccountAsync(session, code, name, type, false, parentId, isActive);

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

    private static async Task InsertVoucherAsync(
        BookSession session,
        VoucherType type,
        string number,
        DateOnly date,
        IReadOnlyList<(Guid AccountId, long AmountMinor)> lines,
        string? narration = null,
        string? reference = null)
    {
        var voucherId = Guid.NewGuid();
        var voucher = new Voucher(
            voucherId,
            type,
            number,
            date,
            narration,
            reference,
            null,
            null,
            false,
            false,
            lines.Select((line, index) => new VoucherLine(
                Guid.NewGuid(),
                voucherId,
                line.AccountId,
                line.AmountMinor,
                null,
                index)).ToList());
        await new VoucherRepository(session).InsertAsync(voucher);
    }
}
