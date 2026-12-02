using Dapper;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

public sealed class PostingServiceTests : PostingTestBase
{
    [Fact]
    public async Task Posts_balanced_manual_voucher_and_allocates_number()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);

        var result = await service.PostManualAsync(Draft(-1000, 1000, new DateOnly(2026, 4, 2)));

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Equal("JV-2026-0001", result.Voucher!.Number);
    }

    [Fact]
    public async Task Rejects_unbalanced_without_writing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);

        var result = await new PostingService(session).PostManualAsync(Draft(-1000, 900, new DateOnly(2026, 4, 2)));

        Assert.False(result.Success);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
    }

    [Fact]
    public async Task Opening_is_dated_day_before_books_start_and_only_one_can_exist()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var opening = OpeningDraft(-500, 500);

        var first = await service.PostOpeningAsync(opening);
        Assert.True(first.Success, string.Join(" ", first.Errors));

        Assert.False((await service.PostOpeningAsync(opening)).Success);
        var date = session.Connection.ExecuteScalar<string>("SELECT date FROM vouchers WHERE type='Opening'");
        Assert.Equal("2026-03-31", date);
    }

    [Fact]
    public async Task Manual_rejects_opening_type()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var draft = new VoucherDraft(VoucherType.Opening, new DateOnly(2026, 3, 31), null, null,
            [new VoucherLineDraft(CashId, -500, null), new VoucherLineDraft(SalesId, 500, null)]);

        var result = await new PostingService(session).PostManualAsync(draft);

        Assert.False(result.Success);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
    }
}
