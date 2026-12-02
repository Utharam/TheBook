using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using TheBook.Data;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.Graphics;

namespace TheBook_App;

/// <summary>
/// The application window. Uses the standard system title bar; theme-aware
/// caption button colors are applied by <see cref="ThemeService"/> where the
/// OS supports title bar customization.
/// </summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        AppHost.MainWindow = this;

        // A professional desktop default; the home stays usable when resized.
        AppWindow.Resize(new SizeInt32(1280, 860));

        AppWindow.SetIcon("Assets/AppIcon.ico");

        var themeService = AppHost.Services.GetRequiredService<ThemeService>();
        themeService.Attach(this);

        var shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        RootFrame.Navigate(typeof(Views.ShellPage));

        ApplySavedTheme(themeService);
        Closed += async (_, _) => await shell.ShutdownAsync();
    }

    /// <summary>
    /// Applies the theme saved in settings.json once it loads; the app starts
    /// on System until then, so the window never waits for file I/O.
    /// </summary>
    private async void ApplySavedTheme(ThemeService themeService)
    {
        try
        {
            var store = AppHost.Services.GetRequiredService<AppSettingsStore>();
            var settings = await store.LoadAsync();
            themeService.Apply(ThemeService.FromName(settings.Theme));
        }
        catch
        {
            // A missing or corrupt settings file keeps the System theme;
            // Settings can always set a new one.
        }
    }
}
