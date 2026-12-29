using System.Data;
using Dapper;
using TheBook.Core;

namespace TheBook.Data.Tests;

public sealed class ForexTests : PostingTestBase
{
    private static BookFeatures FxOn => BookFeatures.Default with { FxEnabled = true };

    private static VoucherLineDraft ForeignCashLine(
        Guid cashId, long baseAmount = -110000, long fxAmount = -100000) =>
        new(cashId, baseAmount, "Foreign cash", "EUR", "1.10", fxAmount, 2);

    private VoucherDraft ForeignDraft(long baseAmount = -110000) =>
        new(VoucherType.Journal, new DateOnly(2026, 4, 2), "Foreign voucher", null,
        [
            ForeignCashLine(CashId, baseAmount),
            new VoucherLineDraft(SalesId, -baseAmount, null),
        ]);

    [Fact]
    public async Task Repository_round_trips_base_and_foreign_line_fields()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);
        var voucherId = Guid.NewGuid();
        var voucher = new Voucher(
            voucherId,
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            "Mixed lines",
            null,
            null,
            null,
            false,
            false,
            [
                new VoucherLine(Guid.NewGuid(), voucherId, CashId, -110000, null, 0),
                new VoucherLine(
                    Guid.NewGuid(), voucherId, SalesId, 110000, "Foreign sale", 1,
                    "EUR", "1.10", 100000, 2),
            ]);

        await repository.InsertAsync(voucher);
        var reloaded = await repository.GetAsync(voucherId);

        Assert.NotNull(reloaded);
        var baseLine = Assert.Single(reloaded!.Lines, line => line.AccountId == CashId);
        Assert.Equal("USD", baseLine.CurrencyCode);
        Assert.Null(baseLine.FxRate);
        Assert.Null(baseLine.FxAmountMinor);
        Assert.Null(baseLine.FxScale);

        var foreignLine = Assert.Single(reloaded.Lines, line => line.AccountId == SalesId);
        Assert.Equal("EUR", foreignLine.CurrencyCode);
        Assert.Equal("1.10", foreignLine.FxRate);
        Assert.Equal(100000, foreignLine.FxAmountMinor);
        Assert.Equal(2, foreignLine.FxScale);

        var rawBase = session.Connection.QuerySingle<RawLineRow>(
            "SELECT currency_code, fx_rate, fx_amount_minor, fx_scale FROM voucher_lines WHERE id = @id;",
            new { id = baseLine.Id.ToString("N") });
        Assert.Equal("USD", rawBase.currency_code);
        Assert.Null(rawBase.fx_rate);
        Assert.Null(rawBase.fx_amount_minor);
        Assert.Null(rawBase.fx_scale);

        var rawForeign = session.Connection.QuerySingle<RawLineRow>(
            "SELECT currency_code, fx_rate, fx_amount_minor, fx_scale FROM voucher_lines WHERE id = @id;",
            new { id = foreignLine.Id.ToString("N") });
        Assert.Equal("EUR", rawForeign.currency_code);
        Assert.Equal("1.10", rawForeign.fx_rate);
        Assert.Equal(100000, rawForeign.fx_amount_minor);
        Assert.Equal(2, rawForeign.fx_scale);
    }

    [Fact]
    public async Task Repository_normalizes_base_currency_lines_even_with_legacy_fx_values()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);
        var voucherId = Guid.NewGuid();
        await repository.InsertAsync(new Voucher(
            voucherId,
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            null,
            null,
            null,
            null,
            false,
            false,
            [new VoucherLine(Guid.NewGuid(), voucherId, CashId, -1000, null, 0, "usd", "1.1", -1000, 2)]));

        var line = Assert.Single(await repository.GetLinesAsync(voucherId));

        Assert.Equal("USD", line.CurrencyCode);
        Assert.Null(line.FxRate);
        Assert.Null(line.FxAmountMinor);
        Assert.Null(line.FxScale);
    }

    [Fact]
    public async Task Manual_foreign_posting_is_rejected_when_disabled_and_accepted_when_enabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);

        var rejected = await service.PostManualAsync(ForeignDraft());

        Assert.False(rejected.Success);
        Assert.Contains(rejected.Errors, error => error.Contains("Forex is disabled", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM number_sequences;"));

        await new BookFeaturesRepository(session).SetAsync(FxOn);
        var accepted = await service.PostManualAsync(ForeignDraft());

        Assert.True(accepted.Success, string.Join(" ", accepted.Errors));
        var voucher = accepted.Voucher!;
        var returnedForeign = Assert.Single(voucher.Lines, line => line.AccountId == CashId);
        Assert.Equal("EUR", returnedForeign.CurrencyCode);
        Assert.Equal("1.10", returnedForeign.FxRate);
        Assert.Equal(-100000, returnedForeign.FxAmountMinor);
        Assert.Equal(2, returnedForeign.FxScale);

        var reloaded = await new VoucherRepository(session).GetAsync(voucher.Id);
        Assert.NotNull(reloaded);
        var persistedForeign = Assert.Single(reloaded!.Lines, line => line.AccountId == CashId);
        Assert.Equal("EUR", persistedForeign.CurrencyCode);
        Assert.Equal("1.10", persistedForeign.FxRate);
        Assert.Equal(-100000, persistedForeign.FxAmountMinor);
        Assert.Equal(2, persistedForeign.FxScale);
        var persistedBase = Assert.Single(reloaded.Lines, line => line.AccountId == SalesId);
        Assert.Equal("USD", persistedBase.CurrencyCode);
        Assert.Null(persistedBase.FxRate);
        Assert.Null(persistedBase.FxAmountMinor);
        Assert.Null(persistedBase.FxScale);
    }

    [Fact]
    public async Task Manual_foreign_posting_preserves_bank_statement_base_amount_override()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        await new BookFeaturesRepository(session).SetAsync(FxOn);

        // 100.00 EUR at 1.10 would be 110.00, but the bank posted 109.00 base.
        var result = await new PostingService(session).PostManualAsync(ForeignDraft(baseAmount: -109000));

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var reloaded = await new VoucherRepository(session).GetAsync(result.Voucher!.Id);
        Assert.Equal(-109000, reloaded!.Lines.Single(line => line.AccountId == CashId).AmountMinor);
        Assert.Equal(-100000, reloaded.Lines.Single(line => line.AccountId == CashId).FxAmountMinor);
    }

    [Fact]
    public async Task Opening_foreign_posting_respects_feature_and_persists_fields()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var opening = new VoucherDraft(
            VoucherType.Opening,
            new DateOnly(2026, 3, 31),
            "Foreign opening",
            null,
            [
                ForeignCashLine(CashId),
                new VoucherLineDraft(SalesId, 110000, null),
            ]);

        var rejected = await service.PostOpeningAsync(opening);

        Assert.False(rejected.Success);
        Assert.Contains(rejected.Errors, error => error.Contains("Forex is disabled", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));

        await new BookFeaturesRepository(session).SetAsync(FxOn);
        var accepted = await service.PostOpeningAsync(opening);

        Assert.True(accepted.Success, string.Join(" ", accepted.Errors));
        var persisted = await new VoucherRepository(session).GetLinesAsync(accepted.Voucher!.Id);
        var foreign = Assert.Single(persisted, line => line.AccountId == CashId);
        Assert.Equal("EUR", foreign.CurrencyCode);
        Assert.Equal("1.10", foreign.FxRate);
        Assert.Equal(-100000, foreign.FxAmountMinor);
        Assert.Equal(2, foreign.FxScale);
    }

    [Fact]
    public async Task Import_batch_respects_feature_and_rolls_back_when_disabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);

        await using (var tx = session.Connection.BeginTransaction(IsolationLevel.Serializable, deferred: false))
        {
            var rejected = await service.PostImportedInTransactionAsync([ForeignDraft()], tx);
            await tx.RollbackAsync();

            Assert.False(rejected.Success);
            Assert.Contains(rejected.Errors, error => error.Contains("Forex is disabled", StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;"));

        await new BookFeaturesRepository(session).SetAsync(FxOn);
        await using (var tx = session.Connection.BeginTransaction(IsolationLevel.Serializable, deferred: false))
        {
            var accepted = await service.PostImportedInTransactionAsync([ForeignDraft()], tx);
            if (!accepted.Success)
            {
                await tx.RollbackAsync();
            }
            else
            {
                await tx.CommitAsync();
            }

            Assert.True(accepted.Success, string.Join(" ", accepted.Errors));
        }

        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM voucher_lines;"));
    }

    [Fact]
    public async Task Reversal_mirrors_foreign_fields_and_succeeds_when_feature_is_disabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var features = new BookFeaturesRepository(session);
        await features.SetAsync(FxOn);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(ForeignDraft());
        Assert.True(original.Success, string.Join(" ", original.Errors));

        await features.SetAsync(BookFeatures.Default with { FxEnabled = false });
        var reversed = await service.ReverseAsync(original.Voucher!.Id, new DateOnly(2026, 4, 3), "Reverse FX");

        Assert.True(reversed.Success, string.Join(" ", reversed.Errors));
        var reversal = reversed.Voucher!;
        var reversalForeign = Assert.Single(reversal.Lines, line => line.AccountId == CashId);
        Assert.Equal(110000, reversalForeign.AmountMinor);
        Assert.Equal("EUR", reversalForeign.CurrencyCode);
        Assert.Equal("1.10", reversalForeign.FxRate);
        Assert.Equal(100000, reversalForeign.FxAmountMinor);
        Assert.Equal(2, reversalForeign.FxScale);

        var reversalBase = Assert.Single(reversal.Lines, line => line.AccountId == SalesId);
        Assert.Equal(-110000, reversalBase.AmountMinor);
        Assert.Equal("USD", reversalBase.CurrencyCode);
        Assert.Null(reversalBase.FxRate);
        Assert.Null(reversalBase.FxAmountMinor);
        Assert.Null(reversalBase.FxScale);

        var reloaded = await new VoucherRepository(session).GetAsync(reversal.Id);
        Assert.NotNull(reloaded);
        var persistedForeign = Assert.Single(reloaded!.Lines, line => line.AccountId == CashId);
        Assert.Equal(110000, persistedForeign.AmountMinor);
        Assert.Equal(100000, persistedForeign.FxAmountMinor);
        Assert.Equal("EUR", persistedForeign.CurrencyCode);
        Assert.Equal("1.10", persistedForeign.FxRate);
        Assert.Equal(2, persistedForeign.FxScale);
        Assert.True((await new VoucherRepository(session).GetAsync(original.Voucher.Id))!.IsReversed);
    }

    [Fact]
    public async Task Reversal_refuses_minimum_fx_amount()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);
        var voucherId = Guid.NewGuid();
        await repository.InsertAsync(new Voucher(
            voucherId,
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            null,
            null,
            null,
            null,
            false,
            false,
            [
                new VoucherLine(
                    Guid.NewGuid(), voucherId, CashId, 1000, null, 0,
                    "EUR", "1.10", long.MinValue, 2),
                new VoucherLine(Guid.NewGuid(), voucherId, SalesId, -1000, null, 1),
            ]));

        var result = await new PostingService(session).ReverseAsync(voucherId, new DateOnly(2026, 4, 3), null);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("minimum representable", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM vouchers WHERE is_reversal = 1;"));
    }

    [Fact]
    public async Task Reversal_refuses_minimum_base_amount()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var repository = new VoucherRepository(session);
        var voucherId = Guid.NewGuid();
        await repository.InsertAsync(new Voucher(
            voucherId,
            VoucherType.Journal,
            "JV-2026-0001",
            new DateOnly(2026, 4, 2),
            null,
            null,
            null,
            null,
            false,
            false,
            [
                new VoucherLine(Guid.NewGuid(), voucherId, CashId, long.MinValue, null, 0),
                new VoucherLine(Guid.NewGuid(), voucherId, SalesId, 1000, null, 1),
            ]));

        var result = await new PostingService(session).ReverseAsync(voucherId, new DateOnly(2026, 4, 3), null);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("minimum representable", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>(
            "SELECT COUNT(*) FROM vouchers WHERE is_reversal = 1;"));
    }

    private sealed record RawLineRow(
        string currency_code,
        string? fx_rate,
        long? fx_amount_minor,
        long? fx_scale);
}
