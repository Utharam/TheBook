using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport.Tally;

namespace TheBook.Reports.Tests;

public sealed class TallyExportOpeningReversalTests : ReportTestBase
{
    [Fact]
    public async Task Exported_closing_balances_match_trial_balance_after_opening_reversal()
    {
        var settings = new BookSettings("Reversed Opening Books", "INR", 2, 4, new DateOnly(2026, 4, 1));
        await using var session = await BookSession.CreateAsync(TempBook(), settings);

        var assets = await InsertAsync(
            session, NewAccount("1", "Assets", AccountType.Asset, isGroup: true));
        var equity = await InsertAsync(
            session, NewAccount("3", "Equity", AccountType.Equity, isGroup: true));
        var revenue = await InsertAsync(
            session, NewAccount("4", "Revenue", AccountType.Revenue, isGroup: true));
        var cash = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset, parentId: assets));
        var capital = await InsertAsync(
            session, NewAccount("3000", "Capital", AccountType.Equity, parentId: equity));
        var sales = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue, parentId: revenue));

        var posting = new PostingService(session);
        var openingResult = await posting.PostOpeningAsync(
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -50000),
                (capital, 50000)));
        Assert.True(openingResult.Success, string.Join(" ", openingResult.Errors));

        var reversal = await posting.ReverseAsync(
            openingResult.Voucher!.Id, new DateOnly(2026, 4, 1), "Reverse opening");
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));

        var replacement = await posting.PostOpeningAsync(
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Replacement opening",
                null,
                (cash, -70000),
                (capital, 70000)));
        Assert.True(replacement.Success, string.Join(" ", replacement.Errors));

        var journal = await posting.PostManualAsync(
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 2),
                "Sale entry",
                null,
                (cash, -1000),
                (sales, 1000)));
        Assert.True(journal.Success, string.Join(" ", journal.Errors));

        var plan = await TallyExportPlanner.BuildAsync(session);
        Assert.False(plan.HasErrors, string.Join(Environment.NewLine, plan.Errors));

        var report = await new TrialBalanceService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2027, 3, 31));
        Assert.True(report.Totals.IsBalanced);

        var expectedClosings = new Dictionary<string, long>
        {
            ["1000"] = -71000,
            ["3000"] = 70000,
            ["4000"] = 1000,
        };
        foreach (var (code, expectedClosing) in expectedClosings)
        {
            var trialRow = Assert.Single(report.Rows, row => row.Code == code && !row.IsGroup);
            var ledger = Assert.Single(plan.Ledgers, ledger => ledger.Name == trialRow.Name);
            var exportedClosing = ledger.OpeningMinor + plan.Vouchers
                .SelectMany(voucher => voucher.Lines)
                .Where(line => line.LedgerName == trialRow.Name)
                .Sum(line => line.AmountMinor);

            Assert.Equal(trialRow.OpeningMinor, ledger.OpeningMinor);
            Assert.Equal(trialRow.ClosingMinor, exportedClosing);
            Assert.Equal(expectedClosing, exportedClosing);
        }
    }
}
