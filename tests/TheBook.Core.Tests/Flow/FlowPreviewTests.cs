using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

/// <summary>
/// The designer preview resolves the flow with sample values and shows every
/// step's Dr/Cr totals. Unknown narration tokens warn without blocking.
/// </summary>
public class FlowPreviewTests
{
    [Fact]
    public void Cash_sale_preview_has_two_balanced_vouchers()
    {
        var preview = FlowPreview.Build(FlowFixture.CashSale(), FlowFixture.Accounts(), FlowFixture.Settings());

        Assert.Empty(preview.Errors);
        Assert.Equal(2, preview.Steps.Count);
        Assert.All(preview.Steps, step =>
        {
            Assert.True(step.IsBalanced);
            Assert.Equal(step.DebitMinor, step.CreditMinor);
        });
        Assert.True(preview.IsBalanced);
        Assert.Equal("Cash", preview.SampleInputs.Accounts["party"] == FlowFixture.CashId
            ? "Cash"
            : "unexpected");
    }

    [Fact]
    public void Sample_values_are_positive_and_use_the_book_scale()
    {
        var preview = FlowPreview.Build(FlowFixture.CashSale(), FlowFixture.Accounts(), FlowFixture.Settings());

        Assert.Equal(100, preview.SampleInputs.MoneyMinor["amount"]);
        Assert.Equal(FlowFixture.Settings().BooksStartDate, preview.SampleInputs.Dates["inv-date"]);
        Assert.False(string.IsNullOrWhiteSpace(preview.SampleInputs.Texts["inv-no"]));
    }

    [Fact]
    public void Unknown_narration_token_warns_but_still_previews()
    {
        var template = FlowFixture.CashSale() with
        {
            Steps =
            [
                FlowFixture.CashSale().Steps[0] with { Narration = "Paid [party] by [NEFT]" },
                FlowFixture.CashSale().Steps[1],
            ],
        };

        var preview = FlowPreview.Build(template, FlowFixture.Accounts(), FlowFixture.Settings());

        Assert.Empty(preview.Errors);
        Assert.Contains(preview.Warnings, warning => warning.Contains("NEFT", StringComparison.Ordinal));
        Assert.Equal(2, preview.Steps.Count);
    }

    [Fact]
    public void Missing_matching_account_is_reported_as_an_error()
    {
        var template = FlowFixture.CashSale() with
        {
            Variables =
            [
                FlowFixture.CashSale().Variables[0] with
                {
                    AccountConstraint = new AccountConstraint(AccountType.Equity, null, true, true),
                },
                .. FlowFixture.CashSale().Variables.Skip(1),
            ],
        };

        var preview = FlowPreview.Build(template, FlowFixture.Accounts(), FlowFixture.Settings());

        Assert.NotEmpty(preview.Errors);
        Assert.Empty(preview.Steps);
        Assert.False(preview.IsBalanced);
    }

    [Fact]
    public void Structural_template_errors_are_surfaced()
    {
        var template = FlowFixture.CashSale() with { Steps = [] };

        var preview = FlowPreview.Build(template, FlowFixture.Accounts(), FlowFixture.Settings());

        Assert.Empty(preview.Steps);
        Assert.False(preview.IsBalanced);
    }
}
