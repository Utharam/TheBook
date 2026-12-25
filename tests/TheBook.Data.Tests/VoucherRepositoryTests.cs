using TheBook.Core;

namespace TheBook.Data.Tests;

/// <summary>
/// Read helpers used by the voucher detail page: siblings of one flow run and
/// the reversal linked to a voucher.
/// </summary>
public sealed class VoucherRepositoryTests : PostingTestBase
{
    [Fact]
    public async Task Get_by_flow_run_returns_only_that_run_in_number_order()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);
        var runId = Guid.NewGuid();
        await repository.InsertAsync(Voucher(runId, "JV-2026-0001", -1000, 1000));
        await repository.InsertAsync(Voucher(runId, "JV-2026-0002", -250, 250));
        await repository.InsertAsync(Voucher(null, "JV-2026-0003", -10, 10));

        var siblings = await repository.GetByFlowRunAsync(runId);

        Assert.Equal(2, siblings.Count);
        Assert.Equal(["JV-2026-0001", "JV-2026-0002"], siblings.Select(v => v.Number).ToList());
        Assert.All(siblings, v => Assert.NotEmpty(v.Lines));
    }

    [Fact]
    public async Task Get_reversal_of_returns_the_linked_reversal_only()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);

        Assert.Null(await repository.GetReversalOfAsync(Guid.NewGuid()));

        var originalId = Guid.NewGuid();
        await repository.InsertAsync(new Voucher(
            originalId, VoucherType.Journal, "JV-2026-0001", new DateOnly(2026, 4, 2),
            "Original", null, null, null, false, false,
            [new VoucherLine(Guid.NewGuid(), originalId, CashId, -1000, null, 0)]));
        await repository.InsertAsync(new Voucher(
            Guid.NewGuid(), VoucherType.Journal, "REV-2026-0001", new DateOnly(2026, 4, 3),
            "Undo", null, null, originalId, true, false,
            [new VoucherLine(Guid.NewGuid(), Guid.NewGuid(), CashId, 1000, null, 0)]));

        var reversal = await repository.GetReversalOfAsync(originalId);

        Assert.NotNull(reversal);
        Assert.Equal("REV-2026-0001", reversal!.Number);
        Assert.True(reversal.IsReversal);
    }

    [Fact]
    public async Task Ordered_ids_follow_date_then_number()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);
        var later = Voucher(null, "JV-2026-0002", -1000, 1000) with { Date = new DateOnly(2026, 4, 3) };
        var earlier = Voucher(null, "JV-2026-0001", -1000, 1000) with { Date = new DateOnly(2026, 4, 2) };
        await repository.InsertAsync(later);
        await repository.InsertAsync(earlier);

        var ids = await repository.GetOrderedIdsAsync();

        Assert.Equal([earlier.Id, later.Id], ids);
    }

    private Voucher Voucher(Guid? flowRunId, string number, long cashAmount, long salesAmount) => new(
        Guid.NewGuid(),
        VoucherType.Journal,
        number,
        new DateOnly(2026, 4, 2),
        "Test voucher",
        null,
        flowRunId,
        null,
        false,
        false,
        [
            new VoucherLine(Guid.NewGuid(), Guid.Empty, CashId, cashAmount, null, 0),
            new VoucherLine(Guid.NewGuid(), Guid.Empty, SalesId, salesAmount, null, 1),
        ]);
}
