using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook.Core.Commands;
using TheBook.Data;
using Windows.System;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;

namespace TheBook_App.Views;

/// <summary>
/// The application shell: command header, navigation rail, and content frame.
/// </summary>
public sealed partial class ShellPage : Page
{
    private readonly ShellViewModel _shell;
    private readonly CommandDispatcher _dispatcher;
    private readonly ThemeService _theme;
    private bool _suppressNavSelection;
    private bool _exitDialogOpen;
    private bool _commandPaletteOpen;

    public ShellPage()
    {
        InitializeComponent();

#if DEBUG
        // Developer-only scaffold; Release builds must never show it.
        NavRail.FooterMenuItems.Add(new NavigationViewItem
        {
            Content = "Debug: Tree table",
            Tag = "DebugTree",
            Icon = new FontIcon { Glyph = "\uE943" },
        });
#endif

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _dispatcher = AppHost.Services.GetRequiredService<CommandDispatcher>();
        _theme = AppHost.Services.GetRequiredService<ThemeService>();
        _theme.ThemeChanged += OnThemeChanged;

        _shell.PropertyChanged += (_, _) => UpdateBookName();
        _shell.BookOpened += OnBookOpened;
        _shell.OpeningBalancesRequested += OnOpeningBalancesRequested;
        _shell.ManualJournalRequested += OnManualJournalRequested;
        _shell.NavigationRequested += OnNavigationRequested;
        _shell.VoucherRequested += OnVoucherRequested;
        UpdateBookName();
        UpdateFooterHints();
        UpdateThemeToggle();

        // Start on the company library; the rail takes over once a book is open.
        ContentFrame.Navigated += OnContentFrameNavigated;
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    private void OnBookOpened()
    {
        var offerOpeningBalances = _shell.IsNewlyCreated;
        _shell.ClearNewlyCreated();

        _ = DispatcherQueue.TryEnqueue(() =>
        {
            _ = NavigateToAsync("Home");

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
            await NavigateToAsync("OpeningBalances");
        }
    }

    private void OnOpeningBalancesRequested(Guid? focusAccountId) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToAsync("OpeningBalances", focusAccountId));

    private void OnNavigationRequested(string tag) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToAsync(tag));

    private void OnVoucherRequested(Guid voucherId) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToVoucherAsync(voucherId));

    private void OnManualJournalRequested(ManualEntryRequest? request) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToAsync("ManualJournal", request));

    private async void OnManualJournalClick(object sender, RoutedEventArgs args) =>
        await NavigateToAsync("ManualJournal");

    /// <summary>
    /// The single navigation path: asking the current page first lets an editor
    /// with unsaved work prompt before anything is discarded.
    /// </summary>
    private async Task NavigateToAsync(string tag, object? parameter = null)
    {
        if (!await ConfirmLeaveCurrentPageAsync())
        {
            SyncRailToContent();
            return;
        }

        var (pageType, railTag) = ResolveDestination(tag);
        SelectRail(railTag);
        ContentFrame.Navigate(pageType, parameter);
    }

    /// <summary>Voucher detail is not a rail destination; clear the rail selection.</summary>
    private async Task NavigateToVoucherAsync(Guid voucherId)
    {
        if (!await ConfirmLeaveCurrentPageAsync())
        {
            SyncRailToContent();
            return;
        }

        SelectRail(null);
        ContentFrame.Navigate(typeof(VoucherDetailPage), voucherId);
    }

    private async Task<bool> ConfirmLeaveCurrentPageAsync()
    {
        if (ContentFrame.Content is INavigationGuard guard)
        {
            return await guard.ConfirmLeaveAsync();
        }

        return true;
    }

    /// <summary>Keeps the rail on the page that is actually showing after a declined leave.</summary>
    private void SyncRailToContent() => SelectRail(RailTagForPage(ContentFrame.Content?.GetType()));

    /// <summary>Maps a page type to the rail item that represents it; null means no rail selection.</summary>
    private static string? RailTagForPage(Type? pageType) => pageType switch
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
        _ => null,
    };

    /// <summary>Maps a navigation tag to its page and the rail item that represents it.</summary>
    private static (Type PageType, string? RailTag) ResolveDestination(string tag) => tag switch
    {
        "Home" => (typeof(HomePage), "Home"),
        "CompanyLibrary" => (typeof(CompanyLibraryPage), null),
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

        _ = NavigateToAsync(tag);
    }

    private void UpdateBookName()
    {
        BookNameText.Text = _shell.BookName;
        ToolTipService.SetToolTip(BookNameText, _shell.BookName);
        UpdateFooterHints();
    }

    private void UpdateFooterHints()
    {
        var shortcuts = CommandCatalog.GlobalShortcuts
            .Where(shortcut => _shell.HasBook || shortcut.Keys is "Alt+G" or "Ctrl+K");
        FooterHintsText.Text = string.Join(
            "    ",
            shortcuts.Select(shortcut => $"{shortcut.Keys}  {shortcut.Label}"));
    }

    private async void OnCompanySwitcherClick(object sender, RoutedEventArgs args) =>
        await NavigateToAsync("CompanyLibrary");

    private async void OnCommandPaletteClick(object sender, RoutedEventArgs args) =>
        await OpenCommandPaletteAsync();

    private async void OnCommandPaletteAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await OpenCommandPaletteAsync();
    }

    private async void OnEntryAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_shell.HasBook || HasOpenContentDialog())
        {
            return;
        }

        args.Handled = true;
        var type = sender.Key switch
        {
            VirtualKey.F4 => VoucherType.Contra,
            VirtualKey.F5 => VoucherType.Payment,
            VirtualKey.F6 => VoucherType.Receipt,
            VirtualKey.F7 => VoucherType.Journal,
            _ => VoucherType.Journal,
        };

        if (!await ConfirmLeaveCurrentPageAsync())
        {
            SyncRailToContent();
            return;
        }

        await NavigateToAsync("ManualJournal", new ManualEntryRequest(type));
    }

    private async Task OpenCommandPaletteAsync()
    {
        if (XamlRoot is null || HasOpenContentDialog())
        {
            return;
        }

        _commandPaletteOpen = true;
        try
        {
            var dialog = new CommandPaletteDialog(_dispatcher.AvailableCommands)
            {
                XamlRoot = XamlRoot,
            };

            await dialog.ShowAsync();

            if (dialog.SelectedCommand is { } command)
            {
                _dispatcher.Execute(command);
            }
        }
        finally
        {
            _commandPaletteOpen = false;
        }
    }

    private bool HasOpenContentDialog()
    {
        if (_exitDialogOpen || _commandPaletteOpen)
        {
            return true;
        }

        if (XamlRoot is null)
        {
            return false;
        }

        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot))
        {
            if (popup.IsOpen && popup.Child is ContentDialog)
            {
                return true;
            }
        }

        return false;
    }

    private async void OnShellKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape)
        {
            return;
        }

        // A ContentDialog owns Escape; never steal it.
        if (HasOpenContentDialog())
        {
            return;
        }

        e.Handled = true;

        if (ContentFrame.Content is HomePage)
        {
            await ShowExitPromptAsync();
            return;
        }

        if (ContentFrame.CanGoBack)
        {
            if (!await ConfirmLeaveCurrentPageAsync())
            {
                return;
            }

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

    private void OnContentFrameNavigated(object sender, NavigationEventArgs e) =>
        SelectRail(RailTagForPage(e.SourcePageType));

    private void OnThemeChanged(AppTheme theme) => UpdateThemeToggle();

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

}
