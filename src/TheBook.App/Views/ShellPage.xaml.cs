using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook.Data;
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
    private bool _suppressNavSelection;

    public ShellPage()
    {
        InitializeComponent();

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _theme = AppHost.Services.GetRequiredService<ThemeService>();

        _shell.PropertyChanged += (_, _) => BookNameText.Text = _shell.BookName;
        _shell.BookOpened += OnBookOpened;
        _shell.OpeningBalancesRequested += OnOpeningBalancesRequested;
        _shell.ManualJournalRequested += () => _ = DispatcherQueue.TryEnqueue(NavigateToManualJournal);
        BookNameText.Text = _shell.BookName;
        UpdateThemeToggle();

        // Start on the company library; the rail takes over once a book is open.
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    private void OnBookOpened()
    {
        var offerOpeningBalances = _shell.IsNewlyCreated;
        _shell.ClearNewlyCreated();

        _ = DispatcherQueue.TryEnqueue(() =>
        {
            SelectNavByTag("Flows");
            ContentFrame.Navigate(typeof(FlowLauncherPage));

            if (offerOpeningBalances)
            {
                _ = OfferOpeningBalancesAsync();
            }
        });
    }

    /// <summary>A dismissible first-run prompt; the new book is usable immediately.</summary>
    private async Task OfferOpeningBalancesAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Set opening balances?",
            Content =
                "Your new book has a starter chart of accounts. Enter opening balances now, " +
                "or do it later from Chart of Accounts or Opening Balances.",
            PrimaryButtonText = "Set opening balances",
            CloseButtonText = "Not now",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            NavigateToOpeningBalances(null);
        }
    }

    private void OnOpeningBalancesRequested(Guid? focusAccountId) =>
        _ = DispatcherQueue.TryEnqueue(() => NavigateToOpeningBalances(focusAccountId));

    private void NavigateToManualJournal()
    {
        NavRail.SelectedItem = null;
        ContentFrame.Navigate(typeof(ManualJournalPage));
    }

    private void OnManualJournalClick(object sender, RoutedEventArgs args) =>
        NavigateToManualJournal();

    private void NavigateToOpeningBalances(Guid? focusAccountId)
    {
        _suppressNavSelection = true;
        try
        {
            SelectNavByTag("OpeningBalances");
        }
        finally
        {
            _suppressNavSelection = false;
        }

        ContentFrame.Navigate(typeof(OpeningBalancesPage), focusAccountId);
    }

    private void SelectNavByTag(string tag)
    {
        foreach (var item in EnumerateItems(NavRail.MenuItems))
        {
            if (item is NavigationViewItem { Tag: string itemTag } && itemTag == tag)
            {
                if (!ReferenceEquals(NavRail.SelectedItem, item))
                {
                    NavRail.SelectedItem = item;
                }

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
        if (_suppressNavSelection)
        {
            return;
        }

        if (args.SelectedItem is not NavigationViewItem { Tag: string tag })
        {
            return;
        }

        switch (tag)
        {
            case "DebugTree":
                ContentFrame.Navigate(typeof(DebugTreeTablePage));
                return;
            case "Accounts":
                ContentFrame.Navigate(typeof(ChartOfAccountsPage));
                return;
            case "OpeningBalances":
                NavigateToOpeningBalances(null);
                return;
            case "Daybook":
                ContentFrame.Navigate(typeof(DaybookPage));
                return;
            case "Ledger":
                ContentFrame.Navigate(typeof(LedgerPage));
                return;
            case "Reports":
                // Reports opens the trial balance; P&L and Balance Sheet join
                // this section in v1.1.
                ContentFrame.Navigate(typeof(TrialBalancePage));
                return;
            case "Flows":
                ContentFrame.Navigate(typeof(FlowLauncherPage));
                return;
            case "Settings":
                ContentFrame.Navigate(typeof(SettingsPage));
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

    private async void OnThemeToggleClick(object sender, RoutedEventArgs args)
    {
        var next = _theme.Current switch
        {
            AppTheme.Light => AppTheme.Dark,
            AppTheme.Dark => AppTheme.System,
            _ => AppTheme.Light,
        };
        _theme.Apply(next);
        UpdateThemeToggle();

        // The header toggle follows the same persistence as the Settings page.
        var settings = AppHost.Services.GetRequiredService<AppSettingsStore>();
        try
        {
            await settings.MutateAsync(current => current with { Theme = ThemeService.ToName(next) });
        }
        catch (Exception exception)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Theme not saved",
                Content = exception.Message,
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Close,
            };
            await dialog.ShowAsync();
        }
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
