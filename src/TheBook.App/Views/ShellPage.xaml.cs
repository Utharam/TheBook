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
    private readonly List<string> _recentScreens = [];
    private bool _suppressNavSelection;
    private bool _exitDialogOpen;
    private bool _commandPaletteOpen;
    private bool _shortcutSheetOpen;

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
        RememberScreen(tag);
    }

    private void RememberScreen(string tag)
    {
        if (tag == "CompanyLibrary")
        {
            return;
        }

        _ = _recentScreens.Remove(tag);
        _recentScreens.Insert(0, tag);
        if (_recentScreens.Count > 5)
        {
            _recentScreens.RemoveRange(5, _recentScreens.Count - 5);
        }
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
        var parts = CommandCatalog.GlobalShortcuts
            .Where(shortcut => _shell.HasBook || shortcut.Keys is "Alt+G" or "Ctrl+K")
            .Select(shortcut => $"{shortcut.Keys}  {shortcut.Label}")
            .ToList();
        parts.Add("F1  Keys");
        if (ContentFrame.Content is IShortcutHints page && !string.IsNullOrWhiteSpace(page.ShortcutHints))
        {
            parts.Add(page.ShortcutHints);
        }

        FooterHintsText.Text = string.Join("    ", parts);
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

        // The draft editor switches its type in place (F4-F7) itself.
        if (ContentFrame.Content is ManualJournalPage)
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
            var commands = await BuildPaletteCommandsAsync();
            var dialog = new CommandPaletteDialog(commands)
            {
                XamlRoot = XamlRoot,
            };

            await dialog.ShowAsync();

            if (dialog.SelectedCommand is { } command)
            {
                await ExecutePaletteCommandAsync(command);
            }
        }
        finally
        {
            _commandPaletteOpen = false;
        }
    }

    /// <summary>Catalog commands plus recent screens, account jumps, and actions.</summary>
    private async Task<IReadOnlyList<AppCommand>> BuildPaletteCommandsAsync()
    {
        var all = _dispatcher.AvailableCommands.ToList();

        if (_shell.Session is { } session)
        {
            try
            {
                var accounts = (await new AccountRepository(session).GetAllAsync())
                    .Where(account => !account.IsGroup && account.IsActive)
                    .OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var account in accounts)
                {
                    all.Add(new AppCommand(
                        $"go.account:{account.Id}",
                        $"Ledger: {account.Code} {account.Name}",
                        "Open this account's ledger statement",
                        CommandGroup.Accounts,
                        CommandScope.Report,
                        null,
                        ["ledger", "account", account.Code, account.Name],
                        true,
                        "ledger-account"));
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                // Account shortcuts are optional; the catalog still opens.
            }
        }

        foreach (var tag in _recentScreens.Take(4))
        {
            all.Add(new AppCommand(
                $"recent.{tag}",
                $"Recent: {DestinationLabel(tag)}",
                "Recently visited screen",
                CommandGroup.Book,
                CommandScope.Global,
                null,
                ["recent", tag, DestinationLabel(tag)],
                tag is not ("CompanyLibrary" or "Settings"),
                tag));
        }

        all.Add(new AppCommand(
            "action.theme",
            "Toggle theme",
            "Cycle System, Light, and Dark",
            CommandGroup.Settings,
            CommandScope.Global,
            null,
            ["theme", "dark", "light", "appearance"],
            false,
            "action-theme"));
        all.Add(new AppCommand(
            "action.backup",
            "Back up book...",
            "Save a copy of the .ledger file",
            CommandGroup.Settings,
            CommandScope.Global,
            null,
            ["backup", "copy", "save", "export"],
            true,
            "action-backup"));
        all.Add(new AppCommand(
            "action.export-tally",
            "Export Tally XML...",
            "Write Masters.xml and Transactions.xml",
            CommandGroup.Settings,
            CommandScope.Global,
            null,
            ["tally", "export", "xml", "masters", "transactions"],
            true,
            "action-export-tally"));
        return all;
    }

    private async Task ExecutePaletteCommandAsync(AppCommand command)
    {
        if (command.Id.StartsWith("go.account:", StringComparison.Ordinal) &&
            Guid.TryParse(command.Id["go.account:".Length..], out var accountId))
        {
            await NavigateToAsync("Ledger", new LedgerNavigationRequest(accountId));
            return;
        }

        switch (command.Target)
        {
            case "action-theme":
                await CycleThemeAsync();
                return;
            case "action-backup":
                await BackupFromPaletteAsync();
                return;
            case "action-export-tally":
                await ExportTallyFromPaletteAsync();
                return;
        }

        _dispatcher.Execute(command);
    }

    private static string DestinationLabel(string tag) => tag switch
    {
        "Home" => "Home",
        "Flows" => "Flows",
        "Daybook" => "Daybook",
        "Ledger" => "Ledger",
        "Reports" => "Reports",
        "TrialBalance" => "Trial balance",
        "ProfitAndLoss" => "Profit & loss",
        "BalanceSheet" => "Balance sheet",
        "OpeningBalances" => "Opening balances",
        "Accounts" => "Chart of accounts",
        "Settings" => "Settings",
        "ManualJournal" => "New entry",
        "CompanyLibrary" => "Company library",
        _ => tag,
    };

    private async Task BackupFromPaletteAsync()
    {
        if (_shell.Session is null)
        {
            return;
        }

        var destination = await FileDialogs.PickSaveAsync("book-backup", "The Book files", ".ledger");
        if (destination is null)
        {
            return;
        }

        try
        {
            var viewModel = AppHost.Services.GetRequiredService<SettingsViewModel>();
            await viewModel.BackupAsync(destination);
            await ShowMessageAsync("Backup saved", $"A backup was saved to {destination}");
        }
        catch (Exception exception)
        {
            await ShowMessageAsync("Backup failed", exception.Message);
        }
    }

    private async Task ExportTallyFromPaletteAsync()
    {
        if (_shell.Session is null)
        {
            return;
        }

        try
        {
            var viewModel = AppHost.Services.GetRequiredService<SettingsViewModel>();
            var plan = await viewModel.BuildTallyExportPlanAsync();
            var dialog = new TallyExportDialog(plan)
            {
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary ||
                dialog.SelectedFolder is not { } folder)
            {
                return;
            }

            await viewModel.ExportTallyAsync(plan, folder);
            await ShowMessageAsync("Tally XML exported", viewModel.StatusText);
        }
        catch (Exception exception)
        {
            await ShowMessageAsync("Export failed", exception.Message);
        }
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }

    private bool HasOpenContentDialog()
    {
        if (_exitDialogOpen || _commandPaletteOpen || _shortcutSheetOpen)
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

    private void OnContentFrameNavigated(object sender, NavigationEventArgs e)
    {
        SelectRail(RailTagForPage(e.SourcePageType));
        UpdateFooterHints();
        if (e.Content is IFocusLanding landing)
        {
            _ = DispatcherQueue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () => landing.FocusOnEntered(e.NavigationMode));
        }
    }

    private async void OnShortcutsAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ShowShortcutCheatSheetAsync();
    }

    private async void OnCompanyLibraryAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (HasOpenContentDialog())
        {
            return;
        }

        args.Handled = true;
        await NavigateToAsync("CompanyLibrary");
    }

    private void OnPeriodAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (HasOpenContentDialog())
        {
            return;
        }

        args.Handled = true;
        if (ContentFrame.Content is IPeriodFocus target)
        {
            target.FocusPeriod();
        }
    }

    private async void OnRailAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (HasOpenContentDialog())
        {
            return;
        }

        var tag = sender.Key switch
        {
            VirtualKey.Number1 => "Home",
            VirtualKey.Number2 => "Flows",
            VirtualKey.Number3 => "Daybook",
            VirtualKey.Number4 => "Ledger",
            VirtualKey.Number5 => "Reports",
            VirtualKey.Number6 => "OpeningBalances",
            VirtualKey.Number7 => "Accounts",
            VirtualKey.Number8 => "Settings",
            _ => null,
        };
        if (tag is null || (!_shell.HasBook && tag is not ("Home" or "Settings")))
        {
            return;
        }

        args.Handled = true;
        await NavigateToAsync(tag);
    }

    private async Task ShowShortcutCheatSheetAsync()
    {
        if (XamlRoot is null || HasOpenContentDialog())
        {
            return;
        }

        _shortcutSheetOpen = true;
        try
        {
            var rows = new List<(string Keys, string Action)>
            {
                ("Alt+G / Ctrl+K", "Go to a screen, account, or action"),
                ("F1", "This shortcut sheet"),
                ("F3", "Company library"),
                ("Alt+1 ... Alt+8", "Home, Flows, Daybook, Ledger, Reports, Opening Balances, Accounts, Settings"),
                ("F4 / F5 / F6 / F7", "New Contra / Payment / Receipt / Journal (in place on a draft)"),
                ("Alt+F2", "Focus the date or period on this screen"),
                ("Esc", "Back; on Home asks before exiting"),
                ("Ctrl+F", "Find on reports, ledger, daybook, accounts, or flows"),
                ("Enter", "Open selected row / voucher / report account, or confirm a picker"),
                ("Tab / Shift+Tab", "Move between fields and controls"),
            };
            if (ContentFrame.Content is IShortcutHints page && !string.IsNullOrWhiteSpace(page.ShortcutHints))
            {
                rows.Add(("This screen", page.ShortcutHints));
            }

            var panel = new StackPanel { Spacing = 10, MinWidth = 480 };
            foreach (var (keys, action) in rows)
            {
                var row = new Grid { ColumnSpacing = 16 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var keyText = new TextBlock
                {
                    Text = keys,
                    FontFamily = (FontFamily)Application.Current.Resources["TheBook.MonoFontFamily"],
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                };
                var actionText = new TextBlock
                {
                    Text = action,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                };
                Grid.SetColumn(actionText, 1);
                row.Children.Add(keyText);
                row.Children.Add(actionText);
                panel.Children.Add(row);
            }

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Keyboard shortcuts",
                Content = new ScrollViewer
                {
                    Content = panel,
                    MaxHeight = 520,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                },
                CloseButtonText = "Close",
                DefaultButton = ContentDialogButton.Close,
            };
            await dialog.ShowAsync();
        }
        finally
        {
            _shortcutSheetOpen = false;
        }
    }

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

    private async void OnThemeToggleClick(object sender, RoutedEventArgs args) =>
        await CycleThemeAsync();

    private async Task CycleThemeAsync()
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
            await ShowMessageAsync("Theme not saved", exception.Message);
        }
    }

}
