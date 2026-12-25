using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace TheBook_App.Services;

/// <summary>The theme the user picked for the app.</summary>
public enum AppTheme
{
    Light,
    Dark,
    System,
}

/// <summary>
/// Applies the app theme to the shell root and, where the OS supports it,
/// to the title bar caption buttons.
/// </summary>
public sealed class ThemeService
{
    private Window? _window;

    public AppTheme Current { get; private set; } = AppTheme.System;

    /// <summary>Raised after a theme was applied so the shell and settings stay in sync.</summary>
    public event Action<AppTheme>? ThemeChanged;

    /// <summary>Parses the theme name stored in settings.json; unknown or empty means System.</summary>
    public static AppTheme FromName(string? name) => name switch
    {
        "Light" => AppTheme.Light,
        "Dark" => AppTheme.Dark,
        _ => AppTheme.System,
    };

    /// <summary>The theme name persisted in settings.json.</summary>
    public static string ToName(AppTheme theme) => theme switch
    {
        AppTheme.Light => "Light",
        AppTheme.Dark => "Dark",
        _ => "System",
    };

    public void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
    }

    /// <summary>
    /// Applies a theme. Root element (and therefore pages, dialogs, and
    /// flyouts) follows immediately; the title bar follows where supported.
    /// </summary>
    public void Apply(AppTheme theme)
    {
        Current = theme;

        if (_window?.Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                AppTheme.Light => ElementTheme.Light,
                AppTheme.Dark => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
            root.ActualThemeChanged -= OnRootThemeChanged;
            if (theme == AppTheme.System)
            {
                root.ActualThemeChanged += OnRootThemeChanged;
            }
        }

        UpdateTitleBar();
        ThemeChanged?.Invoke(theme);
    }

    private void OnRootThemeChanged(FrameworkElement sender, object args) => UpdateTitleBar();

    private void UpdateTitleBar()
    {
        if (_window is null)
        {
            return;
        }

        var titleBar = _window.AppWindow.TitleBar;
        if (!AppWindowTitleBar.IsCustomizationSupported())
        {
            // Windows 10: the system title bar follows the OS theme itself;
            // no custom colors are available, which keeps the standard bar.
            return;
        }

        var isDark = ResolveEffectiveThemeIsDark();
        var background = isDark ? Color.FromArgb(0xFF, 0x09, 0x0D, 0x14) : Color.FromArgb(0xFF, 0xFB, 0xFB, 0xFA);
        var foreground = isDark ? Color.FromArgb(0xFF, 0xF8, 0xFA, 0xFC) : Color.FromArgb(0xFF, 0x0F, 0x17, 0x2A);
        var hover = isDark ? Color.FromArgb(0xFF, 0x16, 0x20, 0x32) : Color.FromArgb(0xFF, 0xF4, 0xF6, 0xF8);

        titleBar.BackgroundColor = background;
        titleBar.ForegroundColor = foreground;
        titleBar.ButtonBackgroundColor = background;
        titleBar.ButtonForegroundColor = foreground;
        titleBar.ButtonHoverBackgroundColor = hover;
        titleBar.ButtonHoverForegroundColor = foreground;
        titleBar.ButtonPressedBackgroundColor = hover;
        titleBar.ButtonPressedForegroundColor = foreground;
        titleBar.ButtonInactiveBackgroundColor = background;
        titleBar.ButtonInactiveForegroundColor = Colors.Gray;
    }

    private bool ResolveEffectiveThemeIsDark()
    {
        if (Current == AppTheme.Dark)
        {
            return true;
        }

        if (Current == AppTheme.Light)
        {
            return false;
        }

        return _window?.Content is FrameworkElement { ActualTheme: ElementTheme.Dark };
    }
}
