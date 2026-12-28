using TheBook.Data;

namespace TheBook_App.Services;

/// <summary>
/// Holds the user's interaction layout (Utharam or Familiar) and resolves the
/// active <see cref="LayoutProfile"/>. Modeled on <see cref="ThemeService"/>:
/// the choice is per user, persisted in settings.json alongside the theme, and
/// never touches book data. Switching layout changes keyboard/interaction
/// only — accounting data, vouchers and reports are unaffected.
/// </summary>
public sealed class LayoutService
{
    private readonly AppSettingsStore _settingsStore;

    public LayoutService(AppSettingsStore settingsStore)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        _settingsStore = settingsStore;
    }

    public AppLayout Current { get; private set; } = AppLayout.Utharam;

    /// <summary>The shortcut profile for the current layout.</summary>
    public LayoutProfile Profile => LayoutProfile.For(Current);

    /// <summary>Raised after a layout was applied so the shell and home stay in sync.</summary>
    public event Action<AppLayout>? LayoutChanged;

    /// <summary>Parses the layout name stored in settings.json; null/unknown/empty means Utharam.</summary>
    public static AppLayout FromName(string? name) =>
        string.Equals(name?.Trim(), "Familiar", StringComparison.OrdinalIgnoreCase)
            ? AppLayout.Familiar
            : AppLayout.Utharam;

    /// <summary>The layout name persisted in settings.json.</summary>
    public static string ToName(AppLayout layout) => layout switch
    {
        AppLayout.Familiar => "Familiar",
        _ => "Utharam",
    };

    /// <summary>Applies a layout in memory and notifies subscribers.</summary>
    public void Apply(AppLayout layout)
    {
        Current = layout;
        LayoutChanged?.Invoke(layout);
    }

    /// <summary>Loads the saved layout from settings.json and applies it.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settingsStore.LoadAsync(cancellationToken);
        Apply(FromName(settings.Layout));
    }

    /// <summary>
    /// Applies a layout and persists it with one atomic read-modify-write, so
    /// the theme and recent books in the same file are preserved.
    /// </summary>
    public async Task ApplyAsync(AppLayout layout, CancellationToken cancellationToken = default)
    {
        Apply(layout);
        await _settingsStore.MutateAsync(
            current => current with { Layout = ToName(layout) },
            cancellationToken);
    }
}
