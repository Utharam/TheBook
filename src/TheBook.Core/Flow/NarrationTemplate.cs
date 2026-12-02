using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TheBook.Core.Flow;

/// <summary>
/// Renders <c>[key]</c> tokens in narration, reference, and memo templates.
/// Tokens share the variable namespace; there is no expression language in v1.
/// <c>[[</c> renders a literal <c>[</c>, unknown tokens stay literal.
/// </summary>
public static partial class NarrationTemplate
{
    [GeneratedRegex(@"\[([A-Za-z][A-Za-z0-9_-]*)\]")]
    private static partial Regex TokenPattern();

    public static string Render(
        string? template,
        FlowInputs inputs,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrEmpty(template))
            return string.Empty;

        var result = new StringBuilder(template.Length);
        var index = 0;
        while (index < template.Length)
        {
            if (template[index] != '[')
            {
                result.Append(template[index]);
                index++;
                continue;
            }

            if (index + 1 < template.Length && template[index + 1] == '[')
            {
                result.Append('[');
                index += 2;
                continue;
            }

            var match = TokenPattern().Match(template, index);
            if (match.Success && match.Index == index)
            {
                var rendered = Resolve(match.Groups[1].Value, inputs, accounts, settings);
                result.Append(rendered ?? match.Value);
                index += match.Length;
                continue;
            }

            result.Append('[');
            index++;
        }

        return result.ToString();
    }

    /// <summary>
    /// The keys appearing as tokens that are not among <paramref name="knownKeys"/>,
    /// used by the template validator for unknown-token warnings.
    /// </summary>
    internal static IReadOnlyList<string> UnknownTokens(string template, IReadOnlyCollection<string> knownKeys)
    {
        var unknown = new List<string>();
        var index = 0;
        while (index < template.Length)
        {
            if (template[index] != '[')
            {
                index++;
                continue;
            }

            if (index + 1 < template.Length && template[index + 1] == '[')
            {
                index += 2;
                continue;
            }

            var match = TokenPattern().Match(template, index);
            if (match.Success && match.Index == index)
            {
                if (!knownKeys.Contains(match.Groups[1].Value))
                    unknown.Add(match.Groups[1].Value);
                index += match.Length;
                continue;
            }

            index++;
        }

        return unknown;
    }

    /// <returns>The rendered value, or <c>null</c> to leave the token literal.</returns>
    private static string? Resolve(
        string key,
        FlowInputs inputs,
        IReadOnlyDictionary<Guid, Account> accounts,
        BookSettings settings)
    {
        if (inputs.Accounts.TryGetValue(key, out var accountId))
            return accounts.TryGetValue(accountId, out var account) ? account.Name : string.Empty;

        if (inputs.Texts.TryGetValue(key, out var text))
            return text;

        if (inputs.Dates.TryGetValue(key, out var date))
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (inputs.MoneyMinor.TryGetValue(key, out var minorUnits))
            return new Money(minorUnits, settings.DecimalPlaces, settings.Currency)
                .Format(CultureInfo.InvariantCulture);

        return null;
    }
}
