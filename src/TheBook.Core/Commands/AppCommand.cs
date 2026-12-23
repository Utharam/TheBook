namespace TheBook.Core.Commands;

public enum CommandGroup
{
    Book,
    Entries,
    Reports,
    Accounts,
    Settings
}

public enum CommandScope
{
    Global,
    Home,
    Report,
    Entry,
    List,
    Picker,
    Modal
}

public sealed record AppCommand(
    string Id,
    string Label,
    string Description,
    CommandGroup Group,
    CommandScope Scope,
    string? Shortcut,
    IReadOnlyList<string> Keywords,
    bool RequiresBook,
    string Target);

public sealed record GlobalShortcut(string Keys, string Label);
