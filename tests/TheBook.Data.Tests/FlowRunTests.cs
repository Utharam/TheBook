using Dapper;
using TheBook.Core.Flow;

namespace TheBook.Data.Tests;

public sealed class FlowRunTests : FlowTestBase
{
    [Fact]
    public async Task GetLastForTemplate_returns_null_when_no_runs()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);

        var run = await new FlowRunRepository(session).GetLastForTemplateAsync(template.Id);

        Assert.Null(run);
    }

    [Fact]
    public async Task GetLastForTemplate_returns_the_newest_run()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        var service = new PostingService(session);

        var first = await service.PostFlowAsync(template, CashSaleInputs(100000));
        Assert.True(first.Success, string.Join(" ", first.Errors));
        var second = await service.PostFlowAsync(
            template,
            CashSaleInputs(250000, invoiceNo: "INV-002"));
        Assert.True(second.Success, string.Join(" ", second.Errors));

        var last = await new FlowRunRepository(session).GetLastForTemplateAsync(template.Id);

        Assert.NotNull(last);
        var inputs = FlowInputsSerializer.Deserialize(last.InputsJson);
        Assert.Equal(250000, inputs.MoneyMinor["amount"]);
        Assert.Equal("INV-002", inputs.Texts["inv-no"]);
        Assert.Equal(2, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM flow_runs"));
    }

    [Fact]
    public async Task GetRecent_returns_newest_runs_with_template_names()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        var service = new PostingService(session);

        Assert.True((await service.PostFlowAsync(template, CashSaleInputs(100000))).Success);
        Assert.True((await service.PostFlowAsync(template, CashSaleInputs(250000))).Success);

        var recent = await new FlowRunRepository(session).GetRecentAsync();

        Assert.Equal(2, recent.Count);
        Assert.Equal(template.Id, recent[0].TemplateId);
        Assert.Equal("Cash Sale", recent[0].TemplateName);
        Assert.True(recent[0].CreatedAt >= recent[1].CreatedAt);
    }

    [Fact]
    public async Task Deactivate_template_marks_it_inactive()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        var repository = new FlowTemplateRepository(session);

        await repository.DeactivateAsync(template.Id);

        var reloaded = await repository.GetAsync(template.Id);
        Assert.NotNull(reloaded);
        Assert.False(reloaded.IsActive);
        var definition = session.Connection.ExecuteScalar<string>(
            "SELECT definition_json FROM flow_templates WHERE id = @id;",
            new { id = template.Id.ToString("N") });
        Assert.Contains("\"isActive\":false", definition);
        Assert.All(await repository.ListAsync(), loaded => Assert.False(loaded.IsActive));
    }

    [Fact]
    public async Task RepeatLast_uses_snapshot_after_template_changes()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        var service = new PostingService(session);
        var first = await service.PostFlowAsync(template, CashSaleInputs(100000));
        Assert.True(first.Success, string.Join(" ", first.Errors));

        var run = await new FlowRunRepository(session).GetLastForTemplateAsync(template.Id);
        Assert.NotNull(run);

        var edited = template with
        {
            Name = "Cash Sale (edited)",
            Steps = template.Steps
                .Select((step, index) => index == 1
                    ? step with { Narration = "Edited narration" }
                    : step)
                .ToArray(),
        };
        var templates = new FlowTemplateRepository(session);
        await templates.SaveAsync(edited);
        Assert.Equal("Cash Sale (edited)", (await templates.GetAsync(template.Id))!.Name);

        var snapshot = FlowTemplateSerializer.Deserialize(run.TemplateSnapshotJson);
        var inputs = FlowInputsSerializer.Deserialize(run.InputsJson);
        Assert.Equal("Cash Sale", snapshot.Name);
        Assert.NotEqual("Edited narration", snapshot.Steps[1].Narration);

        var repeated = await service.PostFlowAsync(snapshot, inputs);

        Assert.True(repeated.Success, string.Join(" ", repeated.Errors));
        Assert.Equal(2, repeated.Vouchers.Count);
        Assert.Equal(
            "Being amount received towards cash sales vide invoice no INV-001 dated 2026-04-05",
            repeated.Vouchers[1].Narration);
    }
}
