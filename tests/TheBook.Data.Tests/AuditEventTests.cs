using System.Text.Json;
using Dapper;
using TheBook.Core;
using TheBook.Data.Audit;

namespace TheBook.Data.Tests;

public sealed class AuditEventTests : PostingTestBase
{
    [Fact]
    public async Task Manual_posting_appends_event_in_same_transaction()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);

        var posted = await new PostingService(session).PostManualAsync(
            Draft(-1000, 1000, new DateOnly(2026, 4, 2)));

        Assert.True(posted.Success, string.Join(" ", posted.Errors));
        var voucher = posted.Voucher!;
        var events = await new AuditEventRepository(session).GetRecentAsync();
        var auditEvent = Assert.Single(events);
        Assert.Equal(AuditEventTypes.VoucherPosted, auditEvent.EventType);
        Assert.Equal(AuditEntityTypes.Voucher, auditEvent.EntityType);
        Assert.Equal(voucher.Id.ToString("N"), auditEvent.EntityId);
        Assert.Contains(voucher.Number, auditEvent.Summary, StringComparison.Ordinal);

        using var details = JsonDocument.Parse(auditEvent.DetailsJson!);
        Assert.Equal(voucher.Number, details.RootElement.GetProperty("voucherNumber").GetString());
        Assert.Equal("Journal", details.RootElement.GetProperty("voucherType").GetString());
        Assert.Equal("2026-04-02", details.RootElement.GetProperty("date").GetString());
        Assert.Equal(2, details.RootElement.GetProperty("lineCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, details.RootElement.GetProperty("flowRunId").ValueKind);
    }

    [Fact]
    public async Task Failed_manual_posting_writes_no_event()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);

        var result = await new PostingService(session).PostManualAsync(
            Draft(-1000, 900, new DateOnly(2026, 4, 2)));

        Assert.False(result.Success);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Opening_posting_appends_opening_event_and_failed_second_adds_none()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);

        var opening = await service.PostOpeningAsync(OpeningDraft(-500, 500));
        Assert.True(opening.Success, string.Join(" ", opening.Errors));

        var events = await new AuditEventRepository(session).GetForEntityAsync(
            AuditEntityTypes.Voucher, opening.Voucher!.Id);
        var auditEvent = Assert.Single(events);
        Assert.Equal(AuditEventTypes.OpeningPosted, auditEvent.EventType);
        Assert.Contains(opening.Voucher.Number, auditEvent.Summary, StringComparison.Ordinal);
        Assert.Contains("opening", auditEvent.Summary, StringComparison.Ordinal);

        var second = await service.PostOpeningAsync(OpeningDraft(-700, 700));
        Assert.False(second.Success);
        Assert.Equal(1, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Reversal_appends_voucher_reversed_event_for_original()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashAndSales(session);
        var service = new PostingService(session);
        var original = await service.PostManualAsync(Draft(-1000, 1000, new DateOnly(2026, 4, 2)));
        Assert.True(original.Success);

        var reversal = await service.ReverseAsync(
            original.Voucher!.Id, new DateOnly(2026, 4, 3), "Duplicate entry");
        Assert.True(reversal.Success, string.Join(" ", reversal.Errors));

        var events = await new AuditEventRepository(session).GetForEntityAsync(
            AuditEntityTypes.Voucher, original.Voucher.Id);
        Assert.Equal(2, events.Count);
        Assert.Equal(AuditEventTypes.VoucherPosted, events[0].EventType);
        var reversed = events[1];
        Assert.Equal(AuditEventTypes.VoucherReversed, reversed.EventType);
        Assert.Equal(AuditEntityTypes.Voucher, reversed.EntityType);
        Assert.Equal(original.Voucher.Id.ToString("N"), reversed.EntityId);
        Assert.Contains(original.Voucher.Number, reversed.Summary, StringComparison.Ordinal);
        Assert.Contains(reversal.Voucher!.Number, reversed.Summary, StringComparison.Ordinal);

        using var details = JsonDocument.Parse(reversed.DetailsJson!);
        Assert.Equal(original.Voucher.Id.ToString("N"), details.RootElement.GetProperty("originalId").GetString());
        Assert.Equal(reversal.Voucher.Id.ToString("N"), details.RootElement.GetProperty("reversalId").GetString());
        Assert.Equal(reversal.Voucher.Number, details.RootElement.GetProperty("reversalNumber").GetString());
        Assert.Equal("2026-04-03", details.RootElement.GetProperty("date").GetString());

        Assert.False((await service.ReverseAsync(
            original.Voucher.Id, new DateOnly(2026, 4, 4), null)).Success);
        Assert.Equal(2, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }

    [Fact]
    public async Task Events_can_be_appended_and_queried_recent_and_by_entity()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        var repository = new AuditEventRepository(session);
        var first = await repository.AppendAsync(
            "custom_event", "custom_entity", "abc", "First", "{\"x\":1}");
        var secondTime = first.OccurredAt.AddMinutes(1);
        var second = new AuditEvent(
            Guid.NewGuid(), secondTime, "custom_event", "custom_entity", "abc", "Second", null);
        await repository.AppendAsync(second);

        Assert.Equal(first, await repository.GetAsync(first.Id));
        Assert.Equal(second, await repository.GetAsync(second.Id));
        Assert.Null(await repository.GetAsync(Guid.NewGuid()));

        var forEntity = await repository.GetForEntityAsync("custom_entity", "abc");
        Assert.Equal([first.Id, second.Id], forEntity.Select(item => item.Id).ToList());
        Assert.Empty(await repository.GetForEntityAsync("custom_entity", "missing"));

        var recent = await repository.GetRecentAsync();
        Assert.Equal([second.Id, first.Id], recent.Select(item => item.Id).ToList());
        Assert.Equal([second.Id], (await repository.GetRecentAsync(1)).Select(item => item.Id).ToList());
        Assert.Empty(await repository.GetRecentAsync(0));
    }
}

public sealed class AuditFlowEventTests : FlowTestBase
{
    [Fact]
    public async Task Flow_posting_logs_voucher_and_flow_events()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);

        var result = await new PostingService(session).PostFlowAsync(template, CashSaleInputs(100000));

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var events = new AuditEventRepository(session);
        Assert.Equal(3, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));

        foreach (var voucher in result.Vouchers)
        {
            var voucherEvents = await events.GetForEntityAsync(AuditEntityTypes.Voucher, voucher.Id);
            var posted = Assert.Single(voucherEvents);
            Assert.Equal(AuditEventTypes.VoucherPosted, posted.EventType);
            using var details = JsonDocument.Parse(posted.DetailsJson!);
            Assert.Equal(
                voucher.FlowRunId!.Value.ToString("N"),
                details.RootElement.GetProperty("flowRunId").GetString());
        }

        var flowRunId = result.Vouchers[0].FlowRunId!.Value;
        var flowEvents = await events.GetForEntityAsync(AuditEntityTypes.FlowRun, flowRunId);
        var flowPosted = Assert.Single(flowEvents);
        Assert.Equal(AuditEventTypes.FlowPosted, flowPosted.EventType);
        Assert.Contains("Cash Sale", flowPosted.Summary, StringComparison.Ordinal);
        using var flowDetails = JsonDocument.Parse(flowPosted.DetailsJson!);
        Assert.Equal(2, flowDetails.RootElement.GetProperty("voucherCount").GetInt32());
        Assert.Equal(2, flowDetails.RootElement.GetProperty("voucherIds").GetArrayLength());
    }

    [Fact]
    public async Task Failed_flow_rolls_back_events_with_the_other_writes()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session, breakStepTwo: true);

        var result = await new PostingService(session).PostFlowAsync(template, CashSaleInputs(100000));

        Assert.False(result.Success);
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM vouchers;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM flow_runs;"));
        Assert.Equal(0, session.Connection.ExecuteScalar<long>("SELECT COUNT(*) FROM audit_events;"));
    }
}
