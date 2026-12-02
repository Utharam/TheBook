using TheBook.Data.Exceptions;

namespace TheBook.Data.Tests;

public sealed class BookLockTests : BookTest
{
    [Fact]
    public async Task Second_open_is_refused_while_first_is_open()
    {
        var path = TempBook();
        await using var first = await BookSession.CreateAsync(path, Settings());

        await Assert.ThrowsAsync<BookLockedException>(() => BookSession.OpenAsync(path));
    }
}
