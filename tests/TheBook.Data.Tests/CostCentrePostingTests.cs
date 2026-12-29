using Dapper;
using TheBook.Core;
using TheBook.Core.CostCentres;

namespace TheBook.Data.Tests;

public sealed class CostCentrePostingTests : PostingTestBase
{
    private Guid NorthId { get; set; }
    private Guid SouthId { get; set; }
    private Guid GroupId { get; set; }
    private Guid InactiveId { get; set; }

    private async Task SeedCostCentresAsync(BookSession session)
    {
        var repository = new CostCentreRepository(session);
        var category = (await repository.EnsurePrimaryCategoryAsync()).Id;
        GroupId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, null, "Regions", "R", IsGroup: true))).Value!.Id;
        NorthId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, GroupId, "North", "N"))).Value!.Id;
        SouthId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, GroupId, "South", "S"))).Value!.Id;
        InactiveId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category, GroupId, "Legacy", "L"))).Value!.Id;
        await repository.DeactivateCentreAsync(InactiveId);
    }

    private static async Task EnableAsync(BookSession session) =>
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { CostCentresEnabled = true });

    private VoucherDraft DraftWithAllocations(
        long cashAmount,
        long salesAmount,
        DateOnly date,
        params CostCentreAllocationInput[] allocations) =>
        new(VoucherType.Journal, date, "Allocated voucher", "CC-1",
        [
            new VoucherLineDraft(CashId, cashAmount, null, CostAllocations: allocations),
            new VoucherLineDraft(SalesId, salesAmount, null),
        ]);

    [Fact]
    public async Task Manual_posting_persists_allocations_and_reloads_in_sort_order()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);

        var result = await new PostingService(session).PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(SouthId, -400),
            new CostCentreAllocationInput(NorthId, -600)));

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var postedLine = result.Voucher!.Lines[0];
        Assert.NotNull(postedLine.CostAllocations);
        Assert.Equal(
            [SouthId, NorthId],
            postedLine.CostAllocations!.Select(a => a.CostCentreId).ToList());
        Assert.Equal([0, 1], postedLine.CostAllocations.Select(a => a.SortOrder).ToList());
        Assert.Null(result.Voucher.Lines[1].CostAllocations);

        var reloaded = await new VoucherRepository(session).GetAsync(result.Voucher.Id);
        Assert.NotNull(reloaded);
        var reloadedAllocations = reloaded!.Lines[0].CostAllocations;
        Assert.NotNull(reloadedAllocations);
        Assert.Equal(
            [
                (SouthId, -400L, 0),
                (NorthId, -600L, 1),
            ],
            reloadedAllocations!.Select(a => (a.CostCentreId, a.AmountMinor, a.SortOrder)).ToList());
        Assert.Null(reloaded.Lines[1].CostAllocations);
        Assert.Equal(2, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM voucher_line_cost_allocations;"));
    }

    [Fact]
    public async Task Posting_allocations_is_rejected_when_feature_is_disabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);

        var result = await new PostingService(session).PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, -1000)));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("disabled", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM voucher_line_cost_allocations;"));
    }

    [Fact]
    public async Task Posting_rejects_allocation_to_centre_in_inactive_category()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);
        var repository = new CostCentreRepository(session);
        var category = (await repository.InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), "Inactive Category"))).Value!;
        var centre = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), category.Id, null, "Projects"))).Value!;
        await repository.DeactivateCategoryAsync(category.Id);

        var refs = await repository.GetRefsAsync();
        Assert.False(refs[centre.Id].IsActive);

        var result = await new PostingService(session).PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(centre.Id, -1000)));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("inactive cost centre", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
    }

    [Fact]
    public async Task Posting_rejects_invalid_allocations_without_writing()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);
        var service = new PostingService(session);

        var sumMismatch = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, -400)));
        Assert.False(sumMismatch.Success);
        Assert.Contains(sumMismatch.Errors, e =>
            e.Contains("does not equal the line amount", StringComparison.OrdinalIgnoreCase));

        var unknown = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(Guid.NewGuid(), -1000)));
        Assert.False(unknown.Success);
        Assert.Contains(unknown.Errors, e => e.Contains("unknown cost centre", StringComparison.OrdinalIgnoreCase));

        var group = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(GroupId, -1000)));
        Assert.False(group.Success);
        Assert.Contains(group.Errors, e => e.Contains("group cost centre", StringComparison.OrdinalIgnoreCase));

        var inactive = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(InactiveId, -1000)));
        Assert.False(inactive.Success);
        Assert.Contains(inactive.Errors, e => e.Contains("inactive cost centre", StringComparison.OrdinalIgnoreCase));

        var wrongSign = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, 1000)));
        Assert.False(wrongSign.Success);
        Assert.Contains(wrongSign.Errors, e => e.Contains("sign", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM voucher_line_cost_allocations;"));
    }

    [Fact]
    public async Task Opening_posting_persists_allocations()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);

        var opening = new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Opening balances",
            null,
            [
                new VoucherLineDraft(CashId, -500, null, CostAllocations:
                    [new CostCentreAllocationInput(NorthId, -500)]),
                new VoucherLineDraft(SalesId, 500, null, CostAllocations:
                    [new CostCentreAllocationInput(SouthId, 500)]),
            ]);

        var result = await new PostingService(session).PostOpeningAsync(opening);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var reloaded = await new VoucherRepository(session).GetAsync(result.Voucher!.Id);
        Assert.Equal(
            [(NorthId, -500L)],
            reloaded!.Lines[0].CostAllocations!.Select(a => (a.CostCentreId, a.AmountMinor)).ToList());
        Assert.Equal(
            [(SouthId, 500L)],
            reloaded.Lines[1].CostAllocations!.Select(a => (a.CostCentreId, a.AmountMinor)).ToList());
    }

    [Fact]
    public async Task Imported_drafts_persist_allocations_in_caller_transaction()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);

        var draft = DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, -600),
            new CostCentreAllocationInput(SouthId, -400));

        await using var tx = session.Connection.BeginTransaction();
        var result = await new PostingService(session).PostImportedInTransactionAsync([draft], tx);
        Assert.True(result.Success, string.Join(" ", result.Errors));
        await tx.CommitAsync();

        var reloaded = await new VoucherRepository(session).GetAsync(result.Vouchers[0].Id);
        Assert.Equal(2, reloaded!.Lines[0].CostAllocations!.Count);
        Assert.Equal(-1000, reloaded.Lines[0].CostAllocations!.Sum(a => a.AmountMinor));
    }

    [Fact]
    public async Task Reversal_mirrors_allocations_even_when_feature_is_disabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, -600),
            new CostCentreAllocationInput(SouthId, -400)));
        Assert.True(original.Success, string.Join(" ", original.Errors));

        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { CostCentresEnabled = false });

        var reversal = await service.ReverseAsync(
            original.Voucher!.Id, new DateOnly(2026, 4, 3), "Duplicate entry");
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));

        var repository = new VoucherRepository(session);
        var reloadedReversal = await repository.GetAsync(reversal.Voucher!.Id);
        var allocations = reloadedReversal!.Lines[0].CostAllocations;
        Assert.NotNull(allocations);
        Assert.Equal(
            [
                (NorthId, 600L, 0),
                (SouthId, 400L, 1),
            ],
            allocations!.Select(a => (a.CostCentreId, a.AmountMinor, a.SortOrder)).ToList());

        var originalAllocations = (await repository.GetAsync(original.Voucher.Id))!.Lines[0].CostAllocations!;
        Assert.Equal(
            [
                (NorthId, -600L, 0),
                (SouthId, -400L, 1),
            ],
            originalAllocations.Select(a => (a.CostCentreId, a.AmountMinor, a.SortOrder)).ToList());
        Assert.NotEqual(originalAllocations[0].Id, allocations[0].Id);
    }

    [Fact]
    public async Task Reversal_refuses_line_with_minimum_allocation_amount()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, -1000)));
        Assert.True(original.Success, string.Join(" ", original.Errors));

        session.Connection.Execute(
            "UPDATE voucher_line_cost_allocations SET amount_minor = @min;",
            new { min = long.MinValue });

        var reversal = await service.ReverseAsync(
            original.Voucher!.Id, new DateOnly(2026, 4, 3), null);

        Assert.False(reversal.Success);
        Assert.Contains(reversal.Errors, e =>
            e.Contains("minimum representable amount", StringComparison.OrdinalIgnoreCase));
        Assert.False((await new VoucherRepository(session).GetAsync(original.Voucher.Id))!.IsReversed);
    }

    [Fact]
    public async Task Leaf_with_posted_allocations_cannot_become_a_group()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await SeedCostCentresAsync(session);
        await EnableAsync(session);
        var posted = await new PostingService(session).PostManualAsync(DraftWithAllocations(
            -1000, 1000, new DateOnly(2026, 4, 2),
            new CostCentreAllocationInput(NorthId, -1000)));
        Assert.True(posted.Success, string.Join(" ", posted.Errors));

        var repository = new CostCentreRepository(session);
        var north = await repository.GetCentreAsync(NorthId);
        var update = await repository.UpdateCentreAsync(north! with { IsGroup = true });

        Assert.False(update.Success);
        Assert.Contains(update.Errors, e =>
            e.Contains("posted allocations cannot be converted", StringComparison.OrdinalIgnoreCase));
    }
}
