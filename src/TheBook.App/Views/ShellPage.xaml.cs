using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The application shell: command header, navigation rail, and content frame.
/// </summary>
public sealed partial class ShellPage : Page
{
    private readonly ShellViewModel _shell;
    private readonly ThemeService _theme;
    private readonly CompanyLibraryViewModel _library;

    public ShellPage()
    {
        InitializeComponent();

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _theme = AppHost.Services.GetRequiredService<ThemeService>();
        _library = AppHost.Services.GetRequiredService<CompanyLibraryViewModel>();

        _shell.PropertyChanged += (_, _) => BookNameText.Text = _shell.BookName;
        _shell.BookOpened += OnBookOpened;
        BookNameText.Text = _shell.BookName;
        UpdateThemeToggle();

        // Start on the company library; the rail takes over once a book is open.
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    private void OnBookOpened()
    {
        _ = DispatcherQueue.TryEnqueue(() =>
        {
            SelectNavByTag("Flows");
            ContentFrame.Navigate(typeof(PlaceholderPage), "Flows");
        });
    }

    private void SelectNavByTag(string tag)
    {
        foreach (var item in EnumerateItems(NavRail.MenuItems))
        {
            if (item is NavigationViewItem { Tag: string itemTag } && itemTag == tag)
            {
                NavRail.SelectedItem = item;
                return;
            }
        }
    }

    private static IEnumerable<object> EnumerateItems(IList<object> items)
    {
        foreach (var item in items)
        {
            yield return item;
        }
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag })
        {
            return;
        }

        if (tag == "DebugTree")
        {
            ContentFrame.Navigate(typeof(DebugTreeTablePage));
            return;
        }

        ContentFrame.Navigate(typeof(PlaceholderPage), tag);
    }

    private void OnCompanySwitcherClick(object sender, RoutedEventArgs args)
    {
        NavRail.SelectedItem = null;
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    private void UpdateThemeToggle()
    {
        ThemeToggleButton.Content = _theme.Current switch
        {
            AppTheme.Light => "Theme: Light",
            AppTheme.Dark => "Theme: Dark",
            _ => "Theme: System",
        };
    }

    private void OnThemeToggleClick(object sender, RoutedEventArgs args)
    {
        var next = _theme.Current switch
        {
            AppTheme.Light => AppTheme.Dark,
            AppTheme.Dark => AppTheme.System,
            _ => AppTheme.Light,
        };
        _theme.Apply(next);
        UpdateThemeToggle();
    }

    private async void OnCommandPaletteAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Command palette",
            Content = "The command palette arrives in a later milestone.",
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }
}
