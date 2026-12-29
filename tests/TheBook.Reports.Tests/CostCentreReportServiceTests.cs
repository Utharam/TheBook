using TheBook.Core;
using TheBook.Core.CostCentres;
using TheBook.Data;
using TheBook.Reports;

namespace TheBook.Reports.Tests;

public sealed class CostCentreReportServiceTests : ReportTestBase
{
    private sealed record Seeded(
        Guid CashId,
        Guid SalesId,
        Guid RentId,
        Guid CategoryId,
        Guid GroupId,
        Guid NorthId,
        Guid SouthId);

    private static async Task<Seeded> SeedAsync(BookSession session)
    {
        var cashId = await InsertAsync(session, NewAccount("1000", "Cash", AccountType.Asset));
        var salesId = await InsertAsync(session, NewAccount("4000", "Sales", AccountType.Revenue));
        var rentId = await InsertAsync(session, NewAccount("5000", "Rent", AccountType.Expense));

        var repository = new CostCentreRepository(session);
        var categoryId = (await repository.EnsurePrimaryCategoryAsync()).Id;
        var groupId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryId, null, "Regions", "R", IsGroup: true))).Value!.Id;
        var northId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryId, groupId, "North", "N"))).Value!.Id;
        var southId = (await repository.InsertCentreAsync(
            new CostCentreInfo(Guid.NewGuid(), categoryId, groupId, "South", "S"))).Value!.Id;

        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { CostCentresEnabled = true });

        return new Seeded(cashId, salesId, rentId, categoryId, groupId, northId, southId);
    }

    private static VoucherDraft AllocatedDraft(
        DateOnly date,
        Guid debitAccountId,
        Guid creditAccountId,
        long amount,
        params CostCentreAllocationInput[] debitAllocations) =>
        new(
            VoucherType.Journal,
            date,
            "Allocated",
            null,
            [
                new VoucherLineDraft(debitAccountId, -amount, null, CostAllocations: debitAllocations),
                new VoucherLineDraft(creditAccountId, amount, null),
            ]);

    [Fact]
    public async Task Summary_ties_out_allocated_plus_unallocated_to_period_lines_and_pnl()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var ids = await SeedAsync(session);

        await PostAsync(session, AllocatedDraft(
            new DateOnly(2026, 4, 2), ids.RentId, ids.CashId, 1000,
            new CostCentreAllocationInput(ids.NorthId, -600),
            new CostCentreAllocationInput(ids.SouthId, -400)));
        await PostAsync(session, AllocatedDraft(
            new DateOnly(2026, 4, 5), ids.RentId, ids.CashId, 300,
            new CostCentreAllocationInput(ids.NorthId, -300)));
        await PostAsync(session, new VoucherDraft(
            VoucherType.Journal,
            new DateOnly(2026, 4, 10),
            "Unallocated sale",
            null,
            [
                new VoucherLineDraft(ids.CashId, -250, null),
                new VoucherLineDraft(ids.SalesId, 250, null),
            ]));

        var service = new CostCentreReportService();
        var summary = await service.BuildAsync(
            session, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));

        Assert.Equal(6, summary.LineCount);
        Assert.Equal(3, summary.AllocationCount);
        var category = Assert.Single(summary.Categories);
        Assert.Equal(ids.CategoryId, category.CategoryId);
        Assert.Equal(-1300, category.AllocatedTotalMinor);
        Assert.Equal(1300, category.AllocatedDebitMinor);
        Assert.Equal(0, category.AllocatedCreditMinor);
        Assert.Equal(1300, category.UnallocatedMinor);
        Assert.Equal(0, category.TotalMinor);
        Assert.Equal(category.TotalMinor, category.AllocatedTotalMinor + category.UnallocatedMinor);
        Assert.Equal(category.TotalMinor, summary.TotalLineAmountMinor);

        var regionRow = category.Rows.Single(row => row.CostCentreId == ids.GroupId);
        Assert.True(regionRow.IsGroup);
        Assert.Equal(-1300, regionRow.NetSignedMinor);
        Assert.Equal(-900, category.Rows.Single(r => r.CostCentreId == ids.NorthId).NetSignedMinor);
        Assert.Equal(-400, category.Rows.Single(r => r.CostCentreId == ids.SouthId).NetSignedMinor);
        Assert.Equal(1300, category.UnallocatedRow.NetSignedMinor);

        // Comparing the revenue/expense slice to the P&L net profit ties out 100%.
        var accounts = await new AccountRepository(session).GetAllAsync();
        var profitAndLossAccounts = accounts
            .Where(account => account.Type is AccountType.Revenue or AccountType.Expense)
            .Select(account => account.Id)
            .ToList();
        var pnl = await new ProfitAndLossService().BuildAsync(
            session, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
        var slice = await service.BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30),
            new CostCentreSummaryFilter(AccountIds: profitAndLossAccounts));

        Assert.Equal(-1050, pnl.Totals.NetProfitMinor);
        Assert.Equal(pnl.Totals.NetProfitMinor, slice.TotalLineAmountMinor);
        Assert.Equal(3, slice.LineCount);
        var sliceCategory = Assert.Single(slice.Categories);
        Assert.Equal(-1300, sliceCategory.AllocatedTotalMinor);
        Assert.Equal(250, sliceCategory.UnallocatedMinor);
        Assert.Equal(slice.TotalLineAmountMinor, sliceCategory.AllocatedTotalMinor + sliceCategory.UnallocatedMinor);
    }

    [Fact]
    public async Task Period_filter_excludes_other_dates_and_intersects_filter_dates()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var ids = await SeedAsync(session);
        await PostAsync(session, AllocatedDraft(
            new DateOnly(2026, 4, 2), ids.RentId, ids.CashId, 100,
            new CostCentreAllocationInput(ids.NorthId, -100)));
        await PostAsync(session, AllocatedDraft(
            new DateOnly(2026, 5, 2), ids.RentId, ids.CashId, 200,
            new CostCentreAllocationInput(ids.NorthId, -200)));

        var service = new CostCentreReportService();

        var april = await service.BuildAsync(
            session, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
        Assert.Equal(2, april.LineCount);
        Assert.Equal(1, april.AllocationCount);
        Assert.Equal(-100, april.Categories[0].AllocatedTotalMinor);

        var both = await service.BuildAsync(
            session, new DateOnly(2026, 4, 1), new DateOnly(2026, 5, 31));
        Assert.Equal(4, both.LineCount);
        Assert.Equal(2, both.AllocationCount);
        Assert.Equal(-300, both.Categories[0].AllocatedTotalMinor);

        var narrowed = await service.BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 6, 30),
            new CostCentreSummaryFilter(From: new DateOnly(2026, 5, 1)));
        Assert.Equal(2, narrowed.LineCount);
        Assert.Equal(-200, narrowed.Categories[0].AllocatedTotalMinor);

        var disjoint = await service.BuildAsync(
            session,
            new DateOnly(2026, 6, 1),
            new DateOnly(2026, 6, 30),
            new CostCentreSummaryFilter(To: new DateOnly(2026, 5, 31)));
        Assert.Equal(0, disjoint.LineCount);
        Assert.Equal(0, disjoint.TotalLineAmountMinor);
        Assert.Single(disjoint.Categories);

        await Assert.ThrowsAsync<ArgumentException>(() => service.BuildAsync(
            session, new DateOnly(2026, 5, 1), new DateOnly(2026, 4, 1)));
    }

    [Fact]
    public async Task Inactive_historical_centres_remain_in_reports_even_when_feature_is_disabled()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var ids = await SeedAsync(session);
        await PostAsync(session, AllocatedDraft(
            new DateOnly(2026, 4, 2), ids.RentId, ids.CashId, 500,
            new CostCentreAllocationInput(ids.NorthId, -500)));

        var repository = new CostCentreRepository(session);
        await repository.DeactivateCentreAsync(ids.NorthId);
        await new BookFeaturesRepository(session).SetAsync(
            BookFeatures.Default with { CostCentresEnabled = false });

        var summary = await new CostCentreReportService().BuildAsync(
            session, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));

        var category = Assert.Single(summary.Categories);
        var north = category.Rows.Single(row => row.CostCentreId == ids.NorthId);
        Assert.False(north.IsActive);
        Assert.Equal(-500, north.NetSignedMinor);
        Assert.Equal(-500, category.AllocatedTotalMinor);
        Assert.Equal(category.TotalMinor, category.AllocatedTotalMinor + category.UnallocatedMinor);
        Assert.Equal(0, summary.TotalLineAmountMinor);
    }

    [Fact]
    public async Task Empty_period_returns_zero_summary_with_master_rows()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var ids = await SeedAsync(session);

        var summary = await new CostCentreReportService().BuildAsync(
            session, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));

        Assert.Equal(0, summary.TotalLineAmountMinor);
        Assert.Equal(0, summary.LineCount);
        Assert.Equal(0, summary.AllocationCount);
        var category = Assert.Single(summary.Categories);
        Assert.Equal(ids.CategoryId, category.CategoryId);
        Assert.Equal(0, category.AllocatedTotalMinor);
        Assert.Equal(0, category.UnallocatedMinor);
        Assert.Equal(0, category.TotalMinor);
        Assert.Contains(category.Rows, row => row.CostCentreId == ids.NorthId && row.NetSignedMinor == 0);
        Assert.True(category.UnallocatedRow.IsUnallocated);
        Assert.Equal(0, category.UnallocatedRow.NetSignedMinor);

        var hidden = await new CostCentreReportService().BuildAsync(
            session,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30),
            new CostCentreSummaryFilter(HideZeroRows: true));
        Assert.Empty(Assert.Single(hidden.Categories).Rows);
    }
}
