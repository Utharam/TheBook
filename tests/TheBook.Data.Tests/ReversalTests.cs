using Dapper;
using TheBook.Core;
using TheBook.Data;

namespace TheBook.Data.Tests;

public sealed class ReversalTests : PostingTestBase
{
    [Fact]
    public async Task Reversal_requires_a_valid_date()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(Draft(-1000, 1000, new DateOnly(2026, 4, 2)));

        var before = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 3, 31), null);

        Assert.False(before.Success);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers WHERE is_reversal=1"));

        var onStart = await service.ReverseAsync(original.Voucher.Id, new DateOnly(2026, 4, 1), null);
        Assert.True(onStart.Success, string.Join(" ", onStart.Errors));
    }

    [Fact]
    public async Task Reversal_of_reversal_is_refused()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(Draft(-1000, 1000, new DateOnly(2026, 4, 2)));
        var reversal = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 4, 3), null);
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));

        var second = await service.ReverseAsync(reversal.Voucher!.Id, new DateOnly(2026, 4, 4), null);

        Assert.False(second.Success);
    }

    [Fact]
    public async Task Reversal_creates_inverse_and_second_reversal_is_refused()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(Draft(-1000, 1000, new DateOnly(2026, 4, 2)));
        var first = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 4, 3), null);

        var second = await service.ReverseAsync(original.Voucher.Id, new DateOnly(2026, 4, 4), null);

        Assert.True(first.Success, string.Join(" ", first.Errors));
        Assert.False(second.Success);
        Assert.True((await new VoucherRepository(session).GetAsync(original.Voucher.Id))!.IsReversed);
    }

    [Fact]
    public async Task Reversal_of_missing_voucher_is_refused()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);

        var result = await new PostingService(session).ReverseAsync(Guid.NewGuid(), new DateOnly(2026, 4, 3), null);

        Assert.False(result.Success);
    }

    [Fact]
    public async Task Opening_voucher_can_be_reversed()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var original = await service.PostOpeningAsync(OpeningDraft(-500, 500));
        Assert.True(original.Success, string.Join(" ", original.Errors));

        var reversal = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 4, 1), null);

        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));
        Assert.Equal(VoucherType.Opening, reversal.Voucher!.Type);
        Assert.Equal("REV-2026-0001", reversal.Voucher.Number);
        Assert.Equal(
            [new VoucherLineDraft(CashId, 500, null), new VoucherLineDraft(SalesId, -500, null)],
            reversal.Voucher.Lines.Select(l => new VoucherLineDraft(l.AccountId, l.AmountMinor, l.Memo)).ToList());

        var reloaded = await new VoucherRepository(session).GetAsync(original.Voucher.Id);
        Assert.True(reloaded!.IsReversed);
    }

    [Fact]
    public async Task New_opening_can_be_posted_after_reversing_the_old_one()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var original = await service.PostOpeningAsync(OpeningDraft(-500, 500));
        Assert.True(original.Success, string.Join(" ", original.Errors));

        var reversal = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 4, 1), null);
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));

        var replacement = await service.PostOpeningAsync(OpeningDraft(-700, 700));

        Assert.True(replacement.Success, string.Join(" ", replacement.Errors));
        Assert.Equal(1, session.Connection.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM vouchers WHERE type='Opening' AND is_reversed=0 AND is_reversal=0"));
    }

    [Fact]
    public async Task Reversal_preserves_type_inverts_lines_and_uses_rev_sequence()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var receipt = new VoucherDraft(VoucherType.Receipt, new DateOnly(2026, 4, 2), "Invoice paid", "INV-7",
            [new VoucherLineDraft(CashId, -1000, null), new VoucherLineDraft(SalesId, 1000, null)]);
        var original = await service.PostManualAsync(receipt);
        Assert.True(original.Success, string.Join(" ", original.Errors));

        var reversal = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 4, 3), "Duplicate entry");

        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));
        var voucher = reversal.Voucher!;
        Assert.Equal("REV-2026-0001", voucher.Number);
        Assert.Equal(VoucherType.Receipt, voucher.Type);
        Assert.Equal(new DateOnly(2026, 4, 3), voucher.Date);
        Assert.Equal("Duplicate entry", voucher.Narration);
        Assert.True(voucher.IsReversal);
        Assert.False(voucher.IsReversed);
        Assert.Equal(original.Voucher.Id, voucher.ReversalOfId);
        Assert.Equal(
            [new VoucherLineDraft(CashId, 1000, null), new VoucherLineDraft(SalesId, -1000, null)],
            voucher.Lines.Select(l => new VoucherLineDraft(l.AccountId, l.AmountMinor, l.Memo)).ToList());

        var repository = new VoucherRepository(session);
        var reloaded = await repository.GetAsync(original.Voucher.Id);
        Assert.True(reloaded!.IsReversed);
    }
}
