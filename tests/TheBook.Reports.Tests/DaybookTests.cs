using TheBook.Core;
using TheBook.Data;

namespace TheBook.Reports.Tests;

public sealed class DaybookTests : ReportTestBase
{
    [Fact]
    public async Task Daybook_filters_by_date_type_and_search()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);

        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 2),
                "Cash sale",
                "INV-1",
                (cash, -1000),
                (sales, 1000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Receipt,
                new DateOnly(2026, 4, 3),
                "Customer payment",
                "RCPT-9",
                (cash, -2000),
                (sales, 2000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 10),
                "Rent",
                "OTHER",
                (cash, -3000),
                (sales, 3000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 5, 1),
                "May sale",
                "MAY-1",
                (cash, -4000),
                (sales, 4000)));

        var service = new DaybookService();
        var windowStart = new DateOnly(2026, 4, 1);
        var windowEnd = new DateOnly(2026, 4, 5);

        var all = await service.GetAsync(session, windowStart, windowEnd, null, null);
        Assert.Equal(2, all.Count);
        Assert.Equal(new[] { new DateOnly(2026, 4, 2), new DateOnly(2026, 4, 3) }, all.Select(e => e.Date));

        var first = all[0];
        Assert.Equal(VoucherType.Journal, first.Type);
        Assert.Equal("Cash sale", first.Narration);
        Assert.Equal("INV-1", first.Reference);
        Assert.Equal(1000, first.DebitMinor);
        Assert.Equal(1000, first.CreditMinor);
        Assert.Equal(2, first.Lines.Count);

        var receipts = await service.GetAsync(session, windowStart, windowEnd, VoucherType.Receipt, null);
        Assert.Single(receipts);
        Assert.Equal("Customer payment", receipts[0].Narration);

        var byNarration = await service.GetAsync(session, windowStart, windowEnd, null, "CUSTOMER");
        Assert.Single(byNarration);
        Assert.Equal("Customer payment", byNarration[0].Narration);

        var byReference = await service.GetAsync(session, windowStart, windowEnd, null, "inv-1");
        Assert.Single(byReference);
        Assert.Equal("INV-1", byReference[0].Reference);

        var byNumber = await service.GetAsync(session, windowStart, windowEnd, null, "JV-2026");
        Assert.Single(byNumber);
        Assert.Equal("JV-2026-0001", byNumber[0].Number);

        var wider = await service.GetAsync(session, windowStart, new DateOnly(2026, 4, 30), null, null);
        Assert.Equal(3, wider.Count);
    }

    [Fact]
    public async Task GetRecent_orders_newest_first_across_dates()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);

        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 2),
                "Oldest",
                null,
                (cash, -1000),
                (sales, 1000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Middle",
                null,
                (cash, -2000),
                (sales, 2000)));
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 5),
                "Newest on the same day",
                null,
                (cash, -3000),
                (sales, 3000)));

        var recent = await new DaybookService().GetRecentAsync(session, 3);

        Assert.Equal(
            new[] { "Newest on the same day", "Middle", "Oldest" },
            recent.Select(entry => entry.Narration));
    }

    [Fact]
    public async Task GetRecent_honors_the_limit()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);

        for (var day = 1; day <= 4; day++)
        {
            await PostAsync(
                session,
                Draft(
                    VoucherType.Journal,
                    new DateOnly(2026, 4, day),
                    $"Entry {day}",
                    null,
                    (cash, -day * 1000),
                    (sales, day * 1000)));
        }

        var recent = await new DaybookService().GetRecentAsync(session, 2);

        Assert.Equal(2, recent.Count);
        Assert.Equal(new[] { "Entry 4", "Entry 3" }, recent.Select(entry => entry.Narration));
    }

    [Fact]
    public async Task GetRecent_includes_lines_and_positive_totals()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);

        await PostAsync(
            session,
            Draft(
                VoucherType.Receipt,
                new DateOnly(2026, 4, 8),
                "Customer payment",
                "RCPT-1",
                (cash, -2500),
                (sales, 2500)));

        var entry = Assert.Single(await new DaybookService().GetRecentAsync(session, 4));

        Assert.Equal(VoucherType.Receipt, entry.Type);
        Assert.Equal("Customer payment", entry.Narration);
        Assert.Equal("RCPT-1", entry.Reference);
        Assert.Equal(2500, entry.DebitMinor);
        Assert.Equal(2500, entry.CreditMinor);
        Assert.Equal(2, entry.Lines.Count);
    }

    [Fact]
    public async Task GetRecent_returns_empty_for_an_empty_book()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var recent = await new DaybookService().GetRecentAsync(session, 4);

        Assert.Empty(recent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetRecent_rejects_a_non_positive_limit(int limit)
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var service = new DaybookService();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.GetRecentAsync(session, limit));
    }

    [Fact]
    public async Task Daybook_filters_vouchers_by_foreign_currency()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var (cash, sales) = await SeedCashAndSalesAsync(session);
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { FxEnabled = true });
        await PostAsync(
            session,
            Draft(
                VoucherType.Journal,
                new DateOnly(2026, 4, 2),
                "Base sale",
                "BASE-1",
                (cash, -1000),
                (sales, 1000)));
        var eur = await new PostingService(session).PostManualAsync(new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 3),
            "EUR sale",
            "EUR-1",
            [
                new VoucherLineDraft(cash, -110000, null, "EUR", "1.10", -100000, 2),
                new VoucherLineDraft(sales, 110000, null),
            ]));
        Assert.True(eur.Success, string.Join(" ", eur.Errors));

        var filtered = await new DaybookService().GetAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30),
            null,
            null,
            currencyCode: "EUR");

        var entry = Assert.Single(filtered);
        Assert.Equal("EUR-1", entry.Reference);
        var fxLine = entry.Lines.Single(line => line.CurrencyCode == "EUR");
        Assert.Equal(-100000, fxLine.FxAmountMinor);
        Assert.Equal("1.10", fxLine.FxRate);
        Assert.Equal(2, fxLine.FxScale);
    }
}
