using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Data;
using Windows.System;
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
    private bool _exitDialogOpen;

    public ShellPage()
    {
        InitializeComponent();

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _theme = AppHost.Services.GetRequiredService<ThemeService>();

        _shell.PropertyChanged += (_, _) => BookNameText.Text = _shell.BookName;
        _shell.BookOpened += OnBookOpened;
        _shell.OpeningBalancesRequested += OnOpeningBalancesRequested;
        _shell.ManualJournalRequested += () =>
            _ = DispatcherQueue.TryEnqueue(() => NavigateTo("ManualJournal"));
        _shell.NavigationRequested += OnNavigationRequested;
        _shell.VoucherRequested += OnVoucherRequested;
        BookNameText.Text = _shell.BookName;
        UpdateThemeToggle();

        Loaded += (_, _) => UpdateChromeLayout();
        SizeChanged += (_, _) => UpdateChromeLayout();

        // Start on the company library; the rail takes over once a book is open.
        ContentFrame.Navigated += OnContentFrameNavigated;
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    /// <summary>
    /// Drops the keyboard-hint text when the window is too narrow for the
    /// command header, so the remaining controls never overlap.
    /// </summary>
    private void UpdateChromeLayout()
    {
        var width = XamlRoot?.Size.Width ?? ActualWidth;
        CommandHintText.Visibility = width < 1100 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnBookOpened()
    {
        var offerOpeningBalances = _shell.IsNewlyCreated;
        _shell.ClearNewlyCreated();

        _ = DispatcherQueue.TryEnqueue(() =>
        {
            NavigateTo("Home");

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
            NavigateTo("OpeningBalances");
        }
    }

    private void OnOpeningBalancesRequested(Guid? focusAccountId) =>
        _ = DispatcherQueue.TryEnqueue(() => NavigateTo("OpeningBalances", focusAccountId));

    private void OnNavigationRequested(string tag) =>
        _ = DispatcherQueue.TryEnqueue(() => NavigateTo(tag));

    private void OnVoucherRequested(Guid voucherId) =>
        _ = DispatcherQueue.TryEnqueue(() => NavigateToVoucher(voucherId));

    private void OnManualJournalClick(object sender, RoutedEventArgs args) =>
        NavigateTo("ManualJournal");

    /// <summary>
    /// The single navigation path: choosing a destination also selects the
    /// matching rail item, so the rail and the content frame cannot disagree.
    /// </summary>
    private void NavigateTo(string tag, object? parameter = null)
    {
        var (pageType, railTag) = ResolveDestination(tag);
        SelectRail(railTag);
        ContentFrame.Navigate(pageType, parameter);
    }

    /// <summary>Voucher detail is not a rail destination; clear the rail selection.</summary>
    private void NavigateToVoucher(Guid voucherId)
    {
        SelectRail(null);
        ContentFrame.Navigate(typeof(VoucherDetailPage), voucherId);
    }

    /// <summary>Maps a navigation tag to its page and the rail item that represents it.</summary>
    private static (Type PageType, string? RailTag) ResolveDestination(string tag) => tag switch
    {
        "Home" => (typeof(HomePage), "Home"),
        "Reports" => (typeof(ReportsPage), "Reports"),
        "TrialBalance" => (typeof(TrialBalancePage), "Reports"),
        "ProfitAndLoss" => (typeof(ProfitAndLossPage), "Reports"),
        "BalanceSheet" => (typeof(BalanceSheetPage), "Reports"),
        "Daybook" => (typeof(DaybookPage), "Daybook"),
        "Ledger" => (typeof(LedgerPage), "Ledger"),
        "Flows" => (typeof(FlowLauncherPage), "Flows"),
        "Accounts" => (typeof(ChartOfAccountsPage), "Accounts"),
        "Settings" => (typeof(SettingsPage), "Settings"),
        "OpeningBalances" => (typeof(OpeningBalancesPage), "OpeningBalances"),
        "ManualJournal" => (typeof(ManualJournalPage), null),
        "DebugTree" => (typeof(DebugTreeTablePage), "DebugTree"),
        _ => (typeof(PlaceholderPage), tag),
    };

    private void SelectRail(string? tag)
    {
        _suppressNavSelection = true;
        try
        {
            if (tag is null)
            {
                NavRail.SelectedItem = null;
                return;
            }

            foreach (var list in new[] { NavRail.MenuItems, NavRail.FooterMenuItems })
            {
                foreach (var item in EnumerateItems(list))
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
        }
        finally
        {
            _suppressNavSelection = false;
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

        NavigateTo(tag);
    }

    private void OnCompanySwitcherClick(object sender, RoutedEventArgs args)
    {
        SelectRail(null);
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    private async void OnShellKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape)
        {
            return;
        }

        // A ContentDialog owns Escape; never steal it.
        if (_exitDialogOpen)
        {
            return;
        }

        // If a dialog popup is open, let it own Escape.
        if (XamlRoot is not null)
        {
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot))
            {
                if (popup.IsOpen && popup.Child is ContentDialog)
                {
                    return;
                }
            }
        }

        e.Handled = true;

        if (ContentFrame.Content is HomePage)
        {
            await ShowExitPromptAsync();
            return;
        }

        if (ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
            return;
        }

        await ShowExitPromptAsync();
    }

    private async Task ShowExitPromptAsync()
    {
        if (_exitDialogOpen)
        {
            return;
        }

        _exitDialogOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Exit The Book?",
                Content = _shell.HasBook
                    ? "Do you want to close the book and exit?"
                    : "Do you want to exit The Book?",
                PrimaryButtonText = "Exit",
                CloseButtonText = "Stay",
                DefaultButton = ContentDialogButton.Close,
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                AppHost.MainWindow?.Close();
            }
        }
        finally
        {
            _exitDialogOpen = false;
        }
    }

    private void OnContentFrameNavigated(object sender, NavigationEventArgs e)
    {
        var tag = e.SourcePageType switch
        {
            Type t when t == typeof(HomePage) => "Home",
            Type t when t == typeof(FlowLauncherPage) || t == typeof(FlowDesignerPage) => "Flows",
            Type t when t == typeof(DaybookPage) => "Daybook",
            Type t when t == typeof(LedgerPage) => "Ledger",
            Type t when t == typeof(ReportsPage)
                || t == typeof(TrialBalancePage)
                || t == typeof(ProfitAndLossPage)
                || t == typeof(BalanceSheetPage) => "Reports",
            Type t when t == typeof(OpeningBalancesPage) => "OpeningBalances",
            Type t when t == typeof(ChartOfAccountsPage) => "Accounts",
            Type t when t == typeof(SettingsPage) => "Settings",
            Type t when t == typeof(DebugTreeTablePage) => "DebugTree",
            Type t when t == typeof(CompanyLibraryPage)
                || t == typeof(ManualJournalPage)
                || t == typeof(VoucherDetailPage) => null,
            _ => null,
        };

        SelectRail(tag);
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
