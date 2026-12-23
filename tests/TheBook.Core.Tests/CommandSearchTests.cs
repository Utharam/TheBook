using TheBook.Core.Commands;

namespace TheBook.Core.Tests;

public class CommandSearchTests
{
    private static AppCommand Make(
        string id,
        string label,
        CommandGroup group = CommandGroup.Book,
        string description = "helper",
        params string[] keywords) =>
        new(id, label, description, group, CommandScope.Global, null, keywords, false, "Home");

    [Theory]
    [InlineData("bs", "report.balance-sheet")]
    [InlineData("BS", "report.balance-sheet")]
    [InlineData("p&l", "report.profit-and-loss")]
    [InlineData("PL", "report.profit-and-loss")]
    [InlineData("coa", "accounts.chart")]
    [InlineData("day book", "report.daybook")]
    [InlineData("backup", "settings.settings")]
    [InlineData("journal", "entry.journal")]
    [InlineData("receipt", "entry.receipt")]
    [InlineData("payment", "entry.payment")]
    [InlineData("contra", "entry.contra")]
    public void Alias_returns_the_expected_first_result(string query, string expectedId)
    {
        var results = CommandSearch.Filter(CommandCatalog.All, query);
        Assert.Equal(expectedId, results[0].Id);
    }

    [Fact]
    public void Empty_query_returns_every_command_in_group_order()
    {
        var results = CommandSearch.Filter(CommandCatalog.All, "  ");
        Assert.Equal(CommandCatalog.All.Count, results.Count);
        Assert.Equal("book.home", results[0].Id);
    }

    [Fact]
    public void No_match_returns_empty()
    {
        Assert.Empty(CommandSearch.Filter(CommandCatalog.All, "zzzz-no-such-command"));
    }

    [Fact]
    public void Ranking_prefers_label_then_keyword_then_contains_then_description()
    {
        var commands = new[]
        {
            Make("description", "Zeta", description: "alpha helper"),
            Make("label-contains", "Zeta alpha", description: "helper"),
            Make("keyword-exact", "Zeta", keywords: "alpha"),
            Make("label-prefix", "Alpha one"),
            Make("label-exact", "Alpha")
        };

        var results = CommandSearch.Filter(commands, "alpha");

        Assert.Equal(
            new[] { "label-exact", "label-prefix", "keyword-exact", "label-contains", "description" },
            results.Select(c => c.Id));
    }

    [Fact]
    public void Ranking_is_case_insensitive()
    {
        var commands = new[] { Make("keyword", "Zeta", keywords: "ALPHA"), Make("label", "Alpha") };

        var results = CommandSearch.Filter(commands, "AlPhA");

        Assert.Equal(new[] { "label", "keyword" }, results.Select(c => c.Id));
    }

    [Fact]
    public void Ties_sort_by_group_order_then_label()
    {
        var commands = new[]
        {
            Make("reports-z", "A zulu", group: CommandGroup.Reports),
            Make("book-b", "A beta", group: CommandGroup.Book),
            Make("book-a", "A alpha", group: CommandGroup.Book),
            Make("entries", "A alpha", group: CommandGroup.Entries)
        };

        var results = CommandSearch.Filter(commands, "a");

        Assert.Equal(
            new[] { "book-a", "book-b", "entries", "reports-z" },
            results.Select(c => c.Id));
    }

    [Fact]
    public void Filter_does_not_mutate_input()
    {
        var commands = new List<AppCommand>
        {
            Make("b", "Beta"),
            Make("a", "Alpha")
        };
        var before = commands.ToArray();

        _ = CommandSearch.Filter(commands, "a");
        _ = CommandSearch.Filter(commands, "");

        Assert.Equal(before, commands);
    }

    [Fact]
    public void Null_query_returns_every_command()
    {
        var results = CommandSearch.Filter(CommandCatalog.All, null);
        Assert.Equal(CommandCatalog.All.Count, results.Count);
    }
}
