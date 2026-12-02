using Dapper;
using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Data.Tests;

public sealed class FlowPostingTests : FlowTestBase
{
    [Fact]
    public async Task PostFlow_creates_two_vouchers_and_one_run()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);

        var result = await new PostingService(session).PostFlowAsync(template, CashSaleInputs(100000));

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Equal(2, result.Vouchers.Count);
        Assert.Equal(VoucherType.Journal, result.Vouchers[0].Type);
        Assert.Equal(VoucherType.Receipt, result.Vouchers[1].Type);
        Assert.Equal("JV-2026-0001", result.Vouchers[0].Number);
        Assert.Equal("RV-2026-0001", result.Vouchers[1].Number);
        Assert.Contains(result.Vouchers[0].Lines, l => l.AccountId == ReceivableId && l.AmountMinor == -100000);
        Assert.Contains(result.Vouchers[1].Lines, l => l.AccountId == CashId && l.AmountMinor == -100000);
        Assert.Equal(2, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
        Assert.Equal(1, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM flow_runs"));

        var run = await new FlowRunRepository(session).GetLastForTemplateAsync(template.Id);
        Assert.NotNull(run);
        var repository = new VoucherRepository(session);
        foreach (var voucher in result.Vouchers)
        {
            var reloaded = await repository.GetAsync(voucher.Id);
            Assert.Equal(run.Id, reloaded!.FlowRunId);
        }
    }

    [Fact]
    public async Task PostFlow_rolls_back_when_step_two_fails()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session, breakStepTwo: true);

        var result = await new PostingService(session).PostFlowAsync(template, CashSaleInputs(100000));

        Assert.False(result.Success);
        Assert.Empty(result.Vouchers);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM flow_runs"));
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM number_sequences"));
    }

    [Fact]
    public async Task PostFlow_rejects_an_opening_step()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var baseTemplate = CashSaleTemplate();
        var openingStep = baseTemplate.Steps[0] with { Type = VoucherType.Opening };
        var template = baseTemplate with
        {
            Steps = [openingStep, baseTemplate.Steps[1]],
        };
        await new FlowTemplateRepository(session).SaveAsync(template);

        var result = await new PostingService(session).PostFlowAsync(template, CashSaleInputs(100000));

        Assert.False(result.Success);
        Assert.Empty(result.Vouchers);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM flow_runs"));
    }

    [Fact]
    public async Task PostFlow_stores_template_snapshot_and_inputs()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        var inputs = CashSaleInputs(123456);

        var result = await new PostingService(session).PostFlowAsync(template, inputs);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        var run = await new FlowRunRepository(session).GetLastForTemplateAsync(template.Id);
        Assert.NotNull(run);
        Assert.Equal(template.Id, run.TemplateId);
        Assert.Equal(FlowTemplateSerializer.Serialize(template), run.TemplateSnapshotJson);
        Assert.Equal(FlowInputsSerializer.Serialize(inputs), run.InputsJson);

        var snapshot = FlowTemplateSerializer.Deserialize(run.TemplateSnapshotJson);
        var storedInputs = FlowInputsSerializer.Deserialize(run.InputsJson);
        Assert.Equal(template.Name, snapshot.Name);
        Assert.Equal(123456, storedInputs.MoneyMinor["amount"]);
        Assert.Equal("INV-001", storedInputs.Texts["inv-no"]);
        Assert.Equal(new DateOnly(2026, 4, 5), storedInputs.Dates["inv-date"]);
    }

    [Fact]
    public async Task Inactive_fixed_account_blocks()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        await new AccountRepository(session).DeactivateAsync(SalesId);

        var result = await new PostingService(session).PostFlowAsync(template, CashSaleInputs(100000));

        Assert.False(result.Success);
        Assert.Contains("inactive", string.Join(" ", result.Errors));
        Assert.Empty(result.Vouchers);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM flow_runs"));
    }

    [Fact]
    public async Task Inactive_template_blocks()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());
        await SeedCashSalesAccounts(session);
        var template = await SaveCashSaleTemplate(session);
        var inactive = template with { IsActive = false };

        var result = await new PostingService(session).PostFlowAsync(inactive, CashSaleInputs(100000));

        Assert.False(result.Success);
        Assert.Contains("inactive", string.Join(" ", result.Errors));
        Assert.Empty(result.Vouchers);
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM vouchers"));
        Assert.Equal(0, session.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM flow_runs"));
    }
}
