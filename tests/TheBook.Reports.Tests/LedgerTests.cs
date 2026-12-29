using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class LedgerTests : ReportTestBase
{
    [Fact]
    public async Task Ledger_running_balance_matches_closing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -50000),
                (sales, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Cash sale",
                "INV-1",
                (cash, -10000),
                (sales, 10000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Payment,
                new DateOnly(2026, 4, 7),
                "Supplier payment",
                "BILL-2",
                (cash, 3000),
                (sales, -3000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 12),
                "More sales",
                null,
                (cash, -5000),
                (sales, 5000)));

        var report = await new LedgerService().GetAsync(
            session,
            cash,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        Assert.Equal(cash, report.AccountId);
        Assert.Equal(-50000, report.OpeningMinor);
        Assert.Equal(3, report.Lines.Count);
        Assert.Equal(new[] { new DateOnly(2026, 4, 5), new DateOnly(2026, 4, 7), new DateOnly(2026, 4, 12) }, report.Lines.Select(l => l.Date));

        var sale = report.Lines[0];
        Assert.Equal(10000, sale.DebitMinor);
        Assert.Equal(0, sale.CreditMinor);
        Assert.Equal(-60000, sale.RunningMinor);
        Assert.Equal("INV-1", sale.Reference);

        var payment = report.Lines[1];
        Assert.Equal(0, payment.DebitMinor);
        Assert.Equal(3000, payment.CreditMinor);
        Assert.Equal(-57000, payment.RunningMinor);

        var last = report.Lines[^1];
        Assert.Equal(-62000, last.RunningMinor);
        Assert.Equal(last.RunningMinor, report.ClosingMinor);
    }

    [Fact]
    public async Task Statement_lines_carry_their_voucher_id_for_click_through()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);
        var posted = await new PostingService(session).PostManualAsync(
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Cash sale",
                null,
                (cash, -10000),
                (sales, 10000)));
        Assert.True(posted.Success, string.Join(" ", posted.Errors));
        var expectedVoucherId = posted.Voucher!.Id;

        var report = await new LedgerService().GetAsync(
            session,
            cash,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30));

        var line = Assert.Single(report.Lines);
        Assert.Equal(expectedVoucherId, line.VoucherId);
    }

    [Fact]
    public async Task Ledger_opening_excludes_period_and_closing_adds_it()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);

        await PostOpeningAsync(
            session,
            Draft(
                VoucherType.Opening,
                new DateOnly(2026, 3, 31),
                "Opening balances",
                null,
                (cash, -50000),
                (sales, 50000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Opening period activity excluded",
                null,
                (cash, -10000),
                (sales, 10000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 5, 5),
                "Later activity",
                null,
                (cash, -20000),
                (sales, 20000)));

        var report = await new LedgerService().GetAsync(
            session,
            cash,
            new DateOnly(2026, 4, 10),
            new DateOnly(2026, 4, 30));

        Assert.Equal(-60000, report.OpeningMinor);
        Assert.Empty(report.Lines);
        Assert.Equal(-60000, report.ClosingMinor);
    }

    [Fact]
    public async Task Ledger_can_filter_fx_lines_by_currency()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { FxEnabled = true });
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Base activity",
                "BASE-1",
                (cash, -10000),
                (sales, 10000)));
        var eur = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 6),
            "EUR activity",
            "EUR-1",
            [
                new VoucherLineDraft(cash, -110000, null, "EUR", "1.10", -100000, 2),
                new VoucherLineDraft(sales, 110000, null),
            ]));
        Assert.True(eur.Success, string.Join(" ", eur.Errors));

        var filtered = await new LedgerService().GetAsync(
            session,
            cash,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30),
            currencyCode: "EUR");

        var line = Assert.Single(filtered.Lines);
        Assert.Equal("EUR-1", line.Reference);
        Assert.Equal("EUR", line.CurrencyCode);
        Assert.Equal(-100000, line.FxAmountMinor);
        Assert.Equal(2, line.FxScale);
        Assert.Equal(0, filtered.OpeningMinor);
        Assert.Equal(-110000, filtered.ClosingMinor);
    }
}
