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

        SetWindowIcon();

        var themeService = AppHost.Services.GetRequiredService<ThemeService>();
        themeService.Attach(this);

        var shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        RootFrame.Navigate(typeof(Views.ShellPage));

        ApplySavedThemeAndLayout(themeService);
        Closed += async (_, _) => await shell.ShutdownAsync();
    }

    /// <summary>
    /// The folder publish carries Assets/AppIcon.ico; a single-file publish
    /// can use the icon embedded in the executable for the title bar.
    /// </summary>
    private void SetWindowIcon()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
            return;
        }

        if (Environment.ProcessPath is { } processPath)
        {
            try
            {
                AppWindow.SetIcon(processPath);
            }
            catch
            {
                // The executable icon is still used by Explorer and the taskbar.
            }
        }
    }

    /// <summary>
    /// Applies the theme and layout saved in settings.json once they load; the
    /// app starts on System theme and the Utharam layout until then, so the
    /// window never waits for file I/O.
    /// </summary>
    private async void ApplySavedThemeAndLayout(ThemeService themeService)
    {
        try
        {
            var store = AppHost.Services.GetRequiredService<AppSettingsStore>();
            var settings = await store.LoadAsync();
            themeService.Apply(ThemeService.FromName(settings.Theme));

            var layoutService = AppHost.Services.GetRequiredService<LayoutService>();
            layoutService.Apply(LayoutService.FromName(settings.Layout));
        }
        catch
        {
            // A missing or corrupt settings file keeps the defaults;
            // Settings can always set new ones.
        }
    }
}
