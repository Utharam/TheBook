using TheBook.Core.Commands;

namespace TheBook.Core.Tests;

public class CommandCatalogTests
{
    [Fact]
    public void Ids_are_unique()
    {
        Assert.Equal(CommandCatalog.All.Count, CommandCatalog.All.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void Targets_are_unique_except_manual_entry_commands()
    {
        var duplicateTarget = Assert.Single(CommandCatalog.All.GroupBy(c => c.Target), g => g.Count() > 1);
        Assert.Equal("ManualJournal", duplicateTarget.Key);
        Assert.Equal(
            new[] { "entry.contra", "entry.journal", "entry.payment", "entry.purchase", "entry.receipt", "entry.sales" },
            duplicateTarget.Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("entry.contra", "F4")]
    [InlineData("entry.payment", "F5")]
    [InlineData("entry.receipt", "F6")]
    [InlineData("entry.journal", "F7")]
    [InlineData("entry.sales", "F8")]
    [InlineData("entry.purchase", "F9")]
    public void Entry_commands_map_to_manual_journal_with_shortcut(string id, string shortcut)
    {
        var command = CommandCatalog.All.Single(c => c.Id == id);

        Assert.Equal("ManualJournal", command.Target);
        Assert.Equal(CommandGroup.Entries, command.Group);
        Assert.Equal(CommandScope.Entry, command.Scope);
        Assert.True(command.RequiresBook);
        Assert.Equal(shortcut, command.Shortcut);
    }

    [Fact]
    public void Features_command_requires_a_book_and_uses_f11()
    {
        var command = CommandCatalog.All.Single(c => c.Id == "book.features");

        Assert.Equal("Features", command.Target);
        Assert.Equal(CommandGroup.Book, command.Group);
        Assert.Equal("F11", command.Shortcut);
        Assert.True(command.RequiresBook);
        Assert.Contains(CommandCatalog.GlobalShortcuts, s => s.Keys == "F11" && s.Label == "Features");
    }

    [Fact]
    public void Global_shortcuts_include_the_new_entry_hint()
    {
        Assert.Contains(CommandCatalog.GlobalShortcuts, s => s.Keys == "F4–F7" && s.Label == "New entry");
    }

    [Fact]
    public void Labels_descriptions_and_keywords_are_present()
    {
        Assert.All(CommandCatalog.All, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Label));
            Assert.False(string.IsNullOrWhiteSpace(c.Description));
            Assert.NotEmpty(c.Keywords);
            Assert.False(string.IsNullOrWhiteSpace(c.Target));
        });
    }

    [Fact]
    public void Targets_are_known_shell_destinations()
    {
        var known = new[] { "Home", "CompanyLibrary", "ManualJournal", "Flows", "BalanceSheet",
            "ProfitAndLoss", "TrialBalance", "Daybook", "Ledger", "Reports", "Accounts",
            "OpeningBalances", "Settings", "AuditNote", "ReviewScan", "BookSettings", "Features",
            "CostCentres", "CostCentreReport", "BillOutstanding" };
        Assert.All(CommandCatalog.All, c => Assert.Contains(c.Target, known));
    }

    [Fact]
    public void Global_shortcuts_pair_alt_g_with_go_to_and_ctrl_k_with_agent()
    {
        Assert.Contains(CommandCatalog.GlobalShortcuts, s => s.Keys == "Alt+G" && s.Label == "Go to");
        Assert.Contains(CommandCatalog.GlobalShortcuts, s => s.Keys == "Ctrl+K" && s.Label == "Agent");
        Assert.DoesNotContain(
            CommandCatalog.GlobalShortcuts,
            s => s.Label.Contains("Commands", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Global_shortcut_keys_are_unique_and_labelled()
    {
        Assert.Equal(
            CommandCatalog.GlobalShortcuts.Count,
            CommandCatalog.GlobalShortcuts.Select(s => s.Keys).Distinct().Count());
        Assert.All(CommandCatalog.GlobalShortcuts, s => Assert.False(string.IsNullOrWhiteSpace(s.Label)));
    }

    [Fact]
    public void Home_and_book_scoped_reports_require_a_book()
    {
        Assert.True(CommandCatalog.All.Single(c => c.Id == "book.home").RequiresBook);
        Assert.True(CommandCatalog.All.Single(c => c.Id == "report.balance-sheet").RequiresBook);
        Assert.False(CommandCatalog.All.Single(c => c.Id == "book.library").RequiresBook);
        Assert.False(CommandCatalog.All.Single(c => c.Id == "settings.settings").RequiresBook);
    }

    [Theory]
    [InlineData("audit.new-note", "AuditNote", "Alt+N")]
    [InlineData("audit.review", "ReviewScan", null)]
    [InlineData("audit.log", "BookSettings", null)]
    public void Audit_commands_require_a_book(string id, string target, string? shortcut)
    {
        var command = CommandCatalog.All.Single(c => c.Id == id);

        Assert.Equal(target, command.Target);
        Assert.Equal(CommandGroup.Audit, command.Group);
        Assert.True(command.RequiresBook);
        Assert.Equal(shortcut, command.Shortcut);
    }

    [Theory]
    [InlineData("costcentres.manage", "CostCentres", CommandGroup.Accounts)]
    [InlineData("reports.costcentres", "CostCentreReport", CommandGroup.Reports)]
    public void Cost_centre_commands_require_a_book(string id, string target, CommandGroup group)
    {
        var command = CommandCatalog.All.Single(c => c.Id == id);

        Assert.Equal(target, command.Target);
        Assert.Equal(group, command.Group);
        Assert.True(command.RequiresBook);
    }

    [Fact]
    public void Bill_outstanding_command_requires_a_book_and_has_expected_metadata()
    {
        var command = CommandCatalog.All.Single(c => c.Id == "reports.billoutstanding");

        Assert.Equal("BillOutstanding", command.Target);
        Assert.Equal(CommandGroup.Reports, command.Group);
        Assert.Equal(CommandScope.Report, command.Scope);
        Assert.True(command.RequiresBook);
        Assert.Contains("bill", command.Keywords);
        Assert.Contains("outstanding", command.Keywords);
        Assert.Contains("ageing", command.Keywords);
        Assert.Contains("receivables", command.Keywords);
        Assert.Contains("payables", command.Keywords);
    }

    [Fact]
    public void Every_group_has_a_display_name()
    {
        foreach (var group in Enum.GetValues<CommandGroup>())
        {
            Assert.False(string.IsNullOrWhiteSpace(CommandCatalog.DisplayName(group)));
        }

        Assert.Equal("Book", CommandCatalog.DisplayName(CommandGroup.Book));
        Assert.Equal("Entries", CommandCatalog.DisplayName(CommandGroup.Entries));
        Assert.Equal("Reports", CommandCatalog.DisplayName(CommandGroup.Reports));
        Assert.Equal("Accounts", CommandCatalog.DisplayName(CommandGroup.Accounts));
        Assert.Equal("Audit", CommandCatalog.DisplayName(CommandGroup.Audit));
        Assert.Equal("Settings", CommandCatalog.DisplayName(CommandGroup.Settings));
    }
}
