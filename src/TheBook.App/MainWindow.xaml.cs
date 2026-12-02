using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using TheBook_App.Services;
using TheBook_App.ViewModels;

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

        AppWindow.SetIcon("Assets/AppIcon.ico");

        var themeService = AppHost.Services.GetRequiredService<ThemeService>();
        themeService.Attach(this);
        themeService.Apply(AppTheme.System);

        var shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        RootFrame.Navigate(typeof(Views.ShellPage));

        Closed += async (_, _) => await shell.ShutdownAsync();
    }
}
