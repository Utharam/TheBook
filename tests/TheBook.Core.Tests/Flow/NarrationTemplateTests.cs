using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

public class NarrationTemplateTests
{
    private static IReadOnlyDictionary<Guid, Account> Accounts() => FlowFixture.Accounts();
    private static BookSettings Settings() => FlowFixture.Settings();
    private static FlowInputs Inputs() => FlowFixture.CashSaleInputs(party: FlowFixture.CashId);

    [Fact]
    public void Narration_replaces_known_tokens_and_leaves_unknown_literal()
    {
        var text = NarrationTemplate.Render("Being [party] [inv-no] [NEFT]", Inputs(), Accounts(), Settings());

        Assert.Equal("Being Cash INV-001 [NEFT]", text);
    }

    [Fact]
    public void Narration_renders_dates_and_money()
    {
        var text = NarrationTemplate.Render("[inv-date] [amount]", Inputs(), Accounts(), Settings());

        Assert.Equal("2026-04-05 1,000.00", text);
    }

    [Fact]
    public void Narration_renders_literal_bracket_for_double_bracket()
    {
        var text = NarrationTemplate.Render("[[NEFT] dated [[today]", Inputs(), Accounts(), Settings());

        Assert.Equal("[NEFT] dated [today]", text);
    }

    [Fact]
    public void Narration_leaves_malformed_brackets_literal()
    {
        var text = NarrationTemplate.Render("[1x] and [oops", Inputs(), Accounts(), Settings());

        Assert.Equal("[1x] and [oops", text);
    }

    [Fact]
    public void Narration_tolerates_null_and_empty_templates()
    {
        Assert.Equal(string.Empty, NarrationTemplate.Render(null!, Inputs(), Accounts(), Settings()));
        Assert.Equal(string.Empty, NarrationTemplate.Render(string.Empty, Inputs(), Accounts(), Settings()));
    }
}
