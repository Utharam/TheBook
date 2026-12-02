using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

/// <summary>
/// The designer's token autocomplete looks for an open <c>[key</c> immediately
/// before the caret. Closed tokens, escaped <c>[[</c>, and invalid keys do not
/// open the suggestion list.
/// </summary>
public class TokenCompletionTests
{
    [Fact]
    public void Finds_an_open_token_at_the_caret()
    {
        var completion = TokenCompletionFinder.Find("Paid to [par", 12);

        Assert.NotNull(completion);
        Assert.Equal(8, completion.Start);
        Assert.Equal("par", completion.Prefix);
    }

    [Fact]
    public void Finds_an_empty_token_right_after_the_bracket()
    {
        var completion = TokenCompletionFinder.Find("Paid to [", 9);

        Assert.NotNull(completion);
        Assert.Equal(8, completion.Start);
        Assert.Equal(string.Empty, completion.Prefix);
    }

    [Fact]
    public void Closed_token_does_not_open_completion()
    {
        Assert.Null(TokenCompletionFinder.Find("Paid to [party]", 15));
    }

    [Fact]
    public void Escaped_bracket_does_not_open_completion()
    {
        Assert.Null(TokenCompletionFinder.Find("Literal [[par", 12));
    }

    [Fact]
    public void Text_after_the_caret_is_ignored()
    {
        var completion = TokenCompletionFinder.Find("Paid to [par] more", 12);

        Assert.NotNull(completion);
        Assert.Equal("par", completion.Prefix);
    }

    [Fact]
    public void Invalid_key_characters_do_not_open_completion()
    {
        Assert.Null(TokenCompletionFinder.Find("Paid to [par ty", 14));
        Assert.Null(TokenCompletionFinder.Find("Paid to [1par", 13));
    }
}
