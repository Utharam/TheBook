using Microsoft.UI.Xaml.Navigation;

namespace TheBook_App.Views;

/// <summary>
/// A small per-session memory of the row/key a page was focused on, so going
/// back from a drill-down (voucher → ledger → voucher, report → ledger) can
/// restore keyboard focus and selection instead of dropping it on the header.
/// </summary>
public static class NavigationFocus
{
    private static readonly Dictionary<string, string> Memory = new(StringComparer.Ordinal);

    public static void Remember(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            _ = Memory.Remove(key);
            return;
        }

        Memory[key] = value;
    }

    public static string? Recall(string key) =>
        Memory.TryGetValue(key, out var value) ? value : null;

    public static Guid? RecallGuid(string key) =>
        Guid.TryParse(Recall(key), out var value) ? value : null;

    public static int? RecallInt(string key) =>
        int.TryParse(Recall(key), out var value) ? value : null;
}

/// <summary>A page that chooses where keyboard focus lands when it is shown.</summary>
public interface IFocusLanding
{
    void FocusOnEntered(NavigationMode mode);
}

/// <summary>A page that contributes shortcut hints to the single shell footer.</summary>
public interface IShortcutHints
{
    string ShortcutHints { get; }
}

/// <summary>A report page whose Period control can be focused with Alt+F2.</summary>
public interface IPeriodFocus
{
    void FocusPeriod();
}
