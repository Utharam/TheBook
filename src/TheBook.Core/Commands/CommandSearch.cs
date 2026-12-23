namespace TheBook.Core.Commands;

/// <summary>
/// Pure filtering and ranking for the Go To palette. Matching is
/// case-insensitive and never mutates the supplied command list.
/// </summary>
public static class CommandSearch
{
    public static IReadOnlyList<AppCommand> Filter(IReadOnlyList<AppCommand> commands, string? query)
    {
        ArgumentNullException.ThrowIfNull(commands);

        var normalized = query?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length == 0)
        {
            // OrderBy is stable, so the catalog's group order is preserved.
            return commands.OrderBy(command => command.Group).ToList();
        }

        return commands
            .Select(command => (Command: command, Rank: Rank(command, normalized)))
            .Where(match => match.Rank >= 0)
            .OrderBy(match => match.Rank)
            .ThenBy(match => match.Command.Group)
            .ThenBy(match => match.Command.Label, StringComparer.OrdinalIgnoreCase)
            .Select(match => match.Command)
            .ToList();
    }

    private static int Rank(AppCommand command, string query)
    {
        var label = command.Label.ToLowerInvariant();
        if (label == query)
        {
            return 0;
        }

        if (label.StartsWith(query, StringComparison.Ordinal))
        {
            return 1;
        }

        var keywords = command.Keywords.Select(keyword => keyword.ToLowerInvariant()).ToList();
        if (keywords.Any(keyword => keyword == query))
        {
            return 2;
        }

        if (keywords.Any(keyword => keyword.StartsWith(query, StringComparison.Ordinal)))
        {
            return 3;
        }

        if (label.Contains(query, StringComparison.Ordinal)
            || keywords.Any(keyword => keyword.Contains(query, StringComparison.Ordinal)))
        {
            return 4;
        }

        return command.Description.ToLowerInvariant().Contains(query, StringComparison.Ordinal) ? 5 : -1;
    }
}
