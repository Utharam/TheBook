using Dapper;
using TheBook.Data.Exceptions;

namespace TheBook.Data.Tests;

public sealed class SchemaVersionTests : BookTest
{
    [Fact]
    public async Task Newer_schema_is_refused()
    {
        var path = TempBook();
        await using (var session = await BookSession.CreateAsync(path, Settings()))
        {
            session.Connection.Execute("PRAGMA user_version = 999");
        }

        await Assert.ThrowsAsync<BookVersionException>(() => BookSession.OpenAsync(path));
    }
}
