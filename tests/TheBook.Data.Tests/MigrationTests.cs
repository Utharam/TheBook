using Dapper;

namespace TheBook.Data.Tests;

public sealed class MigrationTests : BookTest
{
    [Fact]
    public async Task Create_creates_all_tables_and_settings()
    {
        await using var session = await BookSession.CreateAsync(TempBook(), Settings());

        var tables = session.Connection.Query<string>(
            "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name").ToList();

        Assert.Contains("accounts", tables);
        Assert.Contains("vouchers", tables);
        Assert.Contains("voucher_lines", tables);
        Assert.Contains("flow_templates", tables);
        Assert.Contains("flow_runs", tables);
        Assert.Equal("USD", session.Settings.Currency);
    }
}
