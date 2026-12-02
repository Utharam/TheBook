using System.Data;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

public sealed class NumberingTests : PostingTestBase
{
    [Fact]
    public async Task Allocates_per_prefix_and_fiscal_year()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);

        var first = await service.PostManualAsync(Draft(-100, 100, new DateOnly(2026, 4, 2)));
        var second = await service.PostManualAsync(Draft(-100, 100, new DateOnly(2026, 4, 3)));

        Assert.True(first.Success, string.Join(" ", first.Errors));
        Assert.True(second.Success, string.Join(" ", second.Errors));
        Assert.Equal("JV-2026-0001", first.Voucher!.Number);
        Assert.Equal("JV-2026-0002", second.Voucher!.Number);

        await using var tx = session.Connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);
        var sequences = new SequenceRepository(session);
        Assert.Equal(1, await sequences.NextAsync(tx, "SL", 2026));
        Assert.Equal(2, await sequences.NextAsync(tx, "SL", 2026));
        Assert.Equal(1, await sequences.NextAsync(tx, "SL", 2027));
        Assert.Equal(1, await sequences.NextAsync(tx, "RV", 2026));
        await tx.CommitAsync();
    }
}
