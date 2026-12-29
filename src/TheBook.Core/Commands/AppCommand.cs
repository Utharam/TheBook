namespace TheBook.Core.Commands;

public enum CommandGroup
{
    Book,
    Entries,
    Reports,
    Accounts,
    Audit,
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
    string Target)
{
    /// <summary>Readable name for list rows and screen readers instead of the record dump.</summary>
    public override string ToString() => Label;
}

public sealed record GlobalShortcut(string Keys, string Label);
