using System.Text.Json.Nodes;

namespace TheBook.Agent.Tests;

public sealed class ToolCatalogTests
{
    [Fact]
    public void Catalog_exposes_the_v1_read_only_tools_in_order()
    {
        var expected = new[]
        {
            "list_recent_books",
            "book_summary",
            "list_accounts",
            "search_vouchers",
            "daybook",
            "trial_balance",
            "profit_and_loss",
            "balance_sheet",
            "ledger_statement",
        };

        Assert.Equal(expected, ToolCatalog.Tools.Select(tool => tool.Name));
        Assert.Equal(expected.Length, ToolCatalog.Tools.Select(tool => tool.Name).Distinct().Count());
    }

    [Fact]
    public void Every_tool_has_a_description_and_object_schema_that_rejects_extra_arguments()
    {
        foreach (var tool in ToolCatalog.Tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.True(ToolCatalog.TryGet(tool.Name, out var found));
            Assert.Same(tool, found);
            Assert.Equal("object", tool.InputSchema["type"]!.GetValue<string>());
            Assert.NotNull(tool.InputSchema["properties"] as JsonObject);
            Assert.False(tool.InputSchema["additionalProperties"]!.GetValue<bool>());
        }
    }

    [Fact]
    public void Catalog_lookup_is_exact_and_has_no_mutation_tools()
    {
        Assert.False(ToolCatalog.TryGet("post_voucher", out _));
        Assert.False(ToolCatalog.TryGet("BOOK_SUMMARY", out _));
        Assert.False(ToolCatalog.TryGet(null, out _));
        Assert.DoesNotContain(
            ToolCatalog.Tools,
            tool => tool.Name.Contains("post", StringComparison.OrdinalIgnoreCase) ||
                    tool.Name.Contains("create", StringComparison.OrdinalIgnoreCase) ||
                    tool.Name.Contains("delete", StringComparison.OrdinalIgnoreCase));
    }
}
