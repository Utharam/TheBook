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
}
