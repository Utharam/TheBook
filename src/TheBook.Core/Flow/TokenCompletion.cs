namespace TheBook.Core.Flow;

/// <summary>The open token immediately before the caret: where it starts and its typed prefix.</summary>
public sealed record TokenCompletion(int Start, string Prefix);

/// <summary>
/// Finds the <c>[key</c> token being typed at a caret position so the designer
/// can offer autocomplete. Returns null for closed tokens, escaped <c>[[</c>,
/// and invalid key characters.
/// </summary>
public static class TokenCompletionFinder
{
    public static TokenCompletion? Find(string? text, int caret)
    {
        if (string.IsNullOrEmpty(text) || caret <= 0)
            return null;

        if (caret > text.Length)
            caret = text.Length;

        for (var index = caret - 1; index >= 0; index--)
        {
            var character = text[index];
            if (character == ']')
                return null;

            if (character != '[')
                continue;

            if (index > 0 && text[index - 1] == '[')
                return null;

            var prefix = text[(index + 1)..caret];
            if (prefix.Length > 0 && !char.IsLetter(prefix[0]))
                return null;

            foreach (var prefixCharacter in prefix)
            {
                if (!char.IsLetterOrDigit(prefixCharacter) &&
                    prefixCharacter != '_' &&
                    prefixCharacter != '-')
                {
                    return null;
                }
            }

            return new TokenCompletion(index, prefix);
        }

        return null;
    }
}
