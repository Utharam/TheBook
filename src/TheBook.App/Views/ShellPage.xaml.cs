using System.Text.Json;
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
    private const string SavedViewPalettePrefix = "go.savedview:";

    private readonly ShellViewModel _shell;
    private readonly CommandDispatcher _dispatcher;
    private readonly ThemeService _theme;
    private readonly LayoutService _layout;
    private readonly List<string> _recentScreens = [];
    private bool _suppressNavSelection;
    private bool _exitDialogOpen;
    private bool _commandPaletteOpen;
    private bool _agentConsoleOpen;
    private AgentConsoleDialog? _agentConsoleDialog;
    private bool _shortcutSheetOpen;
    private bool _auditNoteOpen;
    private bool _featuresOpen;

    public ShellPage()
    {
        InitializeComponent();

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _dispatcher = AppHost.Services.GetRequiredService<CommandDispatcher>();
        _theme = AppHost.Services.GetRequiredService<ThemeService>();
        _theme.ThemeChanged += OnThemeChanged;
        _layout = AppHost.Services.GetRequiredService<LayoutService>();
        _layout.LayoutChanged += OnLayoutChanged;

        _shell.PropertyChanged += (_, _) => UpdateBookName();
        _shell.BookOpened += OnBookOpened;
        _shell.OpeningBalancesRequested += OnOpeningBalancesRequested;
        _shell.ManualJournalRequested += OnManualJournalRequested;
        _shell.NavigationRequested += OnNavigationRequested;
        _shell.DaybookRequested += OnDaybookRequested;
        _shell.LedgerRequested += OnLedgerRequested;
        _shell.AuditNoteRequested += OnAuditNoteRequested;
        _shell.AuditLogRequested += OnAuditLogRequested;
        _shell.FeaturesRequested += OnFeaturesRequested;
        _shell.FeaturesChanged += OnFeaturesChanged;
        _shell.ExitRequested += OnExitRequested;
        _shell.VoucherRequested += OnVoucherRequested;
        _shell.CommandPaletteRequested += OnCommandPaletteRequested;
        _shell.ShortcutSheetRequested += OnShortcutSheetRequested;
        UpdateBookName();
        ApplyLayoutChrome(_layout.Current);
        UpdateFooterHints();
        UpdateThemeToggle();

        // Start on the company library; the rail takes over once a book is open.
        ContentFrame.Navigated += OnContentFrameNavigated;
        ContentFrame.Navigate(typeof(CompanyLibraryPage));
    }

    private void OnBookOpened()
    {
        var offerOpeningBalances = _shell.IsNewlyCreated;
        var offerSecuritySetup = _shell.TakeOfferSecuritySetup();
        _shell.ClearNewlyCreated();

        _ = DispatcherQueue.TryEnqueue(async () =>
        {
            await NavigateToAsync("Home");

            if (offerSecuritySetup)
            {
                await OfferSecuritySetupAsync();
            }

            if (offerOpeningBalances)
            {
                await OfferOpeningBalancesAsync();
            }
        });
    }

    /// <summary>
    /// Optional prompt after creating a book or importing Tally XML. Skipping
    /// leaves the book unencrypted; the book can still be protected later from
    /// Book Settings.
    /// </summary>
    private async Task OfferSecuritySetupAsync()
    {
        // Tally import raises BookOpened while its progress dialog is still
        // closing; wait for that dialog to dismiss before opening ours.
        for (var attempt = 0; attempt < 100 && HasOpenContentDialog(); attempt++)
        {
            await Task.Delay(100);
        }

        if (XamlRoot is null || HasOpenContentDialog() || _shell.Session is not { IsEncrypted: false } session)
        {
            return;
        }

        var dialog = new BookSecurityDialog { XamlRoot = XamlRoot };
        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary || !dialog.IsValidated)
        {
            return;
        }

        try
        {
            await _shell.ProtectOpenBookAsync(dialog.Username, dialog.Password);
            await ShowMessageAsync(
                "Book protected",
                $"“{session.Settings.Name}” is now encrypted. Keep profile “{dialog.Username}” and its " +
                "password safe — there is no backdoor or recovery key. Backups of this book include " +
                "a copy of its security profile; plaintext exports (CSV, JSON, Tally XML) are not encrypted.");
        }
        catch (Exception exception)
        {
            await ShowMessageAsync("Could not protect the book", exception.Message);
        }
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

    private void OnDaybookRequested(VoucherType? type) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToAsync(
            "Daybook",
            type is { } voucherType ? new DaybookNavigationRequest(voucherType) : null));

    private void OnAuditNoteRequested() =>
        _ = DispatcherQueue.TryEnqueue(() => _ = OpenAuditNoteAsync());

    private void OnAuditLogRequested() =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToAsync("BookSettings", "AuditLog"));

    private void OnFeaturesRequested() =>
        _ = DispatcherQueue.TryEnqueue(() => _ = OpenFeaturesAsync());

    private void OnFeaturesChanged() => _ = DispatcherQueue.TryEnqueue(() =>
    {
        UpdateFooterHints();
        UpdateBookName();
    });

    private async void OnFeaturesClick(object sender, RoutedEventArgs args) =>
        await OpenFeaturesAsync();

    private async void OnFeaturesAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_layout.Profile.IsBindingEnabled("F11") || !_shell.HasBook || HasOpenContentDialog())
        {
            return;
        }

        args.Handled = true;
        await OpenFeaturesAsync();
    }

    /// <summary>
    /// Opens the F11 Features dialog for the open book. A save applies the new
    /// flags to live shell state immediately, so F8/F9 gating and page hints
    /// update without a restart.
    /// </summary>
    private async Task OpenFeaturesAsync()
    {
        if (_featuresOpen || XamlRoot is null || _shell.Session is null)
        {
            return;
        }

        _featuresOpen = true;
        try
        {
            var saved = await FeaturesDialog.ShowAsync(XamlRoot, _shell.Session);
            if (saved is not null)
            {
                _shell.ApplyFeatures(saved);
            }
        }
        finally
        {
            _featuresOpen = false;
            UpdateFooterHints();
            UpdateBookName();
        }
    }

    /// <summary>Opens a general audit note over the current page, without navigating away.</summary>
    private async Task OpenAuditNoteAsync()
    {
        if (_auditNoteOpen || XamlRoot is null || _shell.Session is null)
        {
            return;
        }

        _auditNoteOpen = true;
        try
        {
            await AuditNoteDialog.ShowAsync(
                XamlRoot,
                _shell.Session,
                DateOnly.FromDateTime(DateTime.Now));
        }
        finally
        {
            _auditNoteOpen = false;
        }
    }

    private void OnLedgerRequested(Guid accountId) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToAsync(
            "Ledger",
            new LedgerNavigationRequest(accountId, Source: "Dashboard")));

    private void OnExitRequested() =>
        _ = DispatcherQueue.TryEnqueue(async () => await ShowExitPromptAsync());

    private void OnVoucherRequested(Guid voucherId) =>
        _ = DispatcherQueue.TryEnqueue(() => _ = NavigateToVoucherAsync(voucherId));

    private void OnCommandPaletteRequested() =>
        _ = DispatcherQueue.TryEnqueue(() => _ = OpenCommandPaletteAsync());

    private void OnShortcutSheetRequested() =>
        _ = DispatcherQueue.TryEnqueue(() => _ = ShowShortcutCheatSheetAsync());

    private int _layoutSwitchGeneration;

    private void OnLayoutChanged(AppLayout layout)
    {
        ApplyLayoutChrome(layout);
        UpdateFooterHints();

        // Startup applies the saved layout before the shell is on screen.
        if (!IsLoaded)
        {
            return;
        }

        _ = RunLayoutSwitchAsync(layout);
    }

    /// <summary>
    /// Familiar layout is a full-screen Tally-style workspace: the Utharam
    /// navigation rail is hidden and the content takes the whole width.
    /// </summary>
    private void ApplyLayoutChrome(AppLayout layout)
    {
        var familiar = layout == AppLayout.Familiar;
        NavRail.IsPaneVisible = !familiar;
        if (familiar)
        {
            NavRail.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftMinimal;
            NavRail.IsPaneOpen = false;
        }
        else
        {
            NavRail.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
            NavRail.IsPaneOpen = true;
        }
    }

    /// <summary>
    /// Live layout switch shows a clear busy overlay while the shell re-lands on
    /// the new layout's home: Familiar \u2192 Dashboard; Utharam \u2192 Home.
    /// </summary>
    private async Task RunLayoutSwitchAsync(AppLayout layout)
    {
        var generation = ++_layoutSwitchGeneration;
        LayoutSwitchText.Text = layout == AppLayout.Familiar
            ? "Switching to Familiar layout…"
            : "Switching to Utharam layout…";
        LayoutSwitchOverlay.Visibility = Visibility.Visible;

        try
        {
            // Let the overlay paint before navigation and dashboard work begin.
            await Task.Delay(140);
            if (generation != _layoutSwitchGeneration)
            {
                return;
            }

            if (layout == AppLayout.Familiar)
            {
                if (_shell.HasBook && ContentFrame.Content is HomePage or SettingsPage)
                {
                    await NavigateToAsync("Dashboard");
                }
            }
            else if (_shell.HasBook &&
                     ContentFrame.Content is DashboardPage or GatewayPage or SettingsPage)
            {
                await NavigateToAsync("Home");
            }

            await Task.Delay(80);
        }
        finally
        {
            if (generation == _layoutSwitchGeneration)
            {
                LayoutSwitchOverlay.Visibility = Visibility.Collapsed;
            }
        }
    }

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

        // Familiar layout lands on the Dashboard wherever "Home" is asked for
        // (book open, rail Home, Alt+1); Utharam keeps its Home sheet.
        var effectiveTag = tag == "Home" && _layout.Current == AppLayout.Familiar
            ? "Dashboard"
            : tag;
        if (effectiveTag is "NewLedger" or "AlterLedger" && parameter is null)
        {
            parameter = effectiveTag == "NewLedger" ? "new-ledger" : "alter-ledger";
        }

        var (pageType, railTag) = ResolveDestination(effectiveTag);
        SelectRail(railTag);
        ContentFrame.Navigate(pageType, parameter);
        RememberScreen(effectiveTag);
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
        Type t when t == typeof(HomePage) || t == typeof(DashboardPage) || t == typeof(GatewayPage) => "Home",
        Type t when t == typeof(FlowLauncherPage) || t == typeof(FlowDesignerPage) => "Flows",
        Type t when t == typeof(DaybookPage) => "Daybook",
        Type t when t == typeof(LedgerPage) || t == typeof(SelectLedgerPage) => "Ledger",
        Type t when t == typeof(ReportsPage)
            || t == typeof(ReviewScanPage)
            || t == typeof(TrialBalancePage)
            || t == typeof(ProfitAndLossPage)
            || t == typeof(BalanceSheetPage)
            || t == typeof(CostCentreReportPage)
            || t == typeof(BillOutstandingPage)
            || t == typeof(RatioAnalysisPage) => "Reports",
        Type t when t == typeof(CostCentresPage) || t == typeof(CurrenciesPage) => "Settings",
        Type t when t == typeof(OpeningBalancesPage) => "OpeningBalances",
        Type t when t == typeof(ChartOfAccountsPage) => "Accounts",
        Type t when t == typeof(SettingsPage) || t == typeof(BookSettingsPage) => "Settings",
        _ => null,
    };

    /// <summary>Maps a navigation tag to its page and the rail item that represents it.</summary>
    private static (Type PageType, string? RailTag) ResolveDestination(string tag) => tag switch
    {
        "Home" => (typeof(HomePage), "Home"),
        "Gateway" => (typeof(GatewayPage), "Home"),
        "Dashboard" => (typeof(DashboardPage), "Home"),
        "Ratios" => (typeof(RatioAnalysisPage), "Reports"),
        "CompanyLibrary" => (typeof(CompanyLibraryPage), null),
        "Reports" => (typeof(ReportsPage), "Reports"),
        "ReviewScan" => (typeof(ReviewScanPage), "Reports"),
        "TrialBalance" => (typeof(TrialBalancePage), "Reports"),
        "ProfitAndLoss" => (typeof(ProfitAndLossPage), "Reports"),
        "BalanceSheet" => (typeof(BalanceSheetPage), "Reports"),
        "Daybook" => (typeof(DaybookPage), "Daybook"),
        "Ledger" => (typeof(LedgerPage), "Ledger"),
        // Gateway D→A→L lands here: pick an account, Enter opens its statement.
        // The rail stays on Ledger; Esc goes back to the Gateway.
        "SelectLedger" => (typeof(SelectLedgerPage), "Ledger"),
        "Flows" => (typeof(FlowLauncherPage), "Flows"),
        "FlowDesigner" => (typeof(FlowDesignerPage), "Flows"),
        "Accounts" => (typeof(ChartOfAccountsPage), "Accounts"),
        "Settings" => (typeof(SettingsPage), "Settings"),
        "BookSettings" => (typeof(BookSettingsPage), "Settings"),
        "OpeningBalances" => (typeof(OpeningBalancesPage), "OpeningBalances"),
        "ManualJournal" => (typeof(ManualJournalPage), null),
        "CostCentres" => (typeof(CostCentresPage), "Settings"),
        "Currencies" => (typeof(CurrenciesPage), "Settings"),
        "NewLedger" => (typeof(ChartOfAccountsPage), "Accounts"),
        "AlterLedger" => (typeof(ChartOfAccountsPage), "Accounts"),
        "CostCentreReport" => (typeof(CostCentreReportPage), "Reports"),
        "BillOutstanding" => (typeof(BillOutstandingPage), "Reports"),
        "About" => (typeof(AboutPage), null),
        _ => (typeof(HomePage), "Home"),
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
        FeaturesButton.Visibility = _shell.HasBook ? Visibility.Visible : Visibility.Collapsed;
        FeaturesButton.IsEnabled = _shell.HasBook;
        UpdateFooterHints();
    }

    private void UpdateFooterHints()
    {
        // Footer hints resolve through the active layout profile, so Familiar
        // mode lists the individual F4-F7 voucher keys it adds.
        var parts = _layout.Profile.FooterHints
            .Where(hint => (_shell.HasBook || hint.Keys is "Alt+G" or "Ctrl+K" or "F1") &&
                (hint.Keys is not ("F8" or "F9") || _shell.SalesPurchaseEnabled) &&
                (hint.Keys is not "Alt+C" || _shell.CostCentresEnabled) &&
                (hint.Keys is not "Alt+B" || _shell.BillByBillEnabled))
            .Select(hint => $"{hint.Keys}  {hint.Label}")
            .ToList();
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
        if (!_layout.Profile.IsBindingEnabled("Alt+G"))
        {
            return;
        }

        args.Handled = true;
        await OpenCommandPaletteAsync();
    }

    private async void OnAgentConsoleAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_layout.Profile.IsBindingEnabled("Ctrl+K"))
        {
            return;
        }

        if (_agentConsoleOpen)
        {
            // Ctrl+K while the console is open only returns focus to its input;
            // it must never stack a second dialog.
            args.Handled = true;
            _agentConsoleDialog?.FocusInput();
            return;
        }

        if (HasOpenContentDialog())
        {
            return;
        }

        args.Handled = true;
        await OpenAgentConsoleAsync();
    }

    /// <summary>
    /// Opens the read-only Agent console. The dialog session owns its own
    /// conversation and read-only tool host; the shell only guards against
    /// duplicate dialogs and supplies the current open-book context.
    /// </summary>
    private async void OnAgentClick(object sender, RoutedEventArgs args)
    {
        if (!HasOpenContentDialog())
        {
            await OpenAgentConsoleAsync();
        }
    }

    private async Task OpenAgentConsoleAsync()
    {
        if (XamlRoot is null || _agentConsoleOpen || HasOpenContentDialog())
        {
            return;
        }

        _agentConsoleOpen = true;
        AgentConsoleViewModel? viewModel = null;
        try
        {
            viewModel = new AgentConsoleViewModel(
                AppHost.Services.GetRequiredService<AgentConsoleService>(),
                () => _shell.Session?.Path,
                () => _shell.BookName,
                () => _shell.ActiveSecurityUsername,
                () => _shell.ActiveSecurityPassword);
            var dialog = new AgentConsoleDialog(viewModel)
            {
                XamlRoot = XamlRoot,
            };
            _agentConsoleDialog = dialog;
            await dialog.ShowAsync();
        }
        finally
        {
            _agentConsoleDialog = null;
            _agentConsoleOpen = false;
            viewModel?.Dispose();
        }
    }

    private async void OnEntryAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_shell.HasBook || HasOpenContentDialog())
        {
            return;
        }

        // The draft editor switches its type in place (F4-F9) itself.
        if (ContentFrame.Content is ManualJournalPage)
        {
            return;
        }

        // The voucher type for an F-key resolves through the layout profile;
        // F8/F9 resolve only in Familiar, so they stay inert in Utharam.
        var type = _layout.Profile.TryResolveEntryType(sender.Key.ToString());
        if (type is null)
        {
            return;
        }

        // Hide-only Sales & Purchase flag: F8/F9 do nothing while it is off.
        if ((type is VoucherType.Sales or VoucherType.Purchase) && !_shell.SalesPurchaseEnabled)
        {
            return;
        }

        args.Handled = true;

        if (!await ConfirmLeaveCurrentPageAsync())
        {
            SyncRailToContent();
            return;
        }

        await NavigateToAsync("ManualJournal", new ManualEntryRequest(type.Value));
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
                        $"Ledger: {account.Name}",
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

            try
            {
                var preferencesStore = AppHost.Services.GetRequiredService<ReportPreferencesStore>();
                var preferences = await preferencesStore.LoadAsync(session.Path);
                var savedViews = (preferences.SavedViews ?? [])
                    .Where(view =>
                        view is not null &&
                        view.Id != Guid.Empty &&
                        SavedReportViewTags.IsValid(view.ReportTag) &&
                        !string.IsNullOrWhiteSpace(view.Name))
                    .OrderBy(view => SavedViewReportOrder(view.ReportTag))
                    .ThenBy(view => SavedReportViews.NormalizeName(view.Name), StringComparer.OrdinalIgnoreCase)
                    .ThenBy(view => SavedReportViews.NormalizeName(view.Name), StringComparer.Ordinal)
                    .ThenBy(view => view.CreatedAtUtc)
                    .ThenBy(view => view.Id)
                    .ToList();
                foreach (var view in savedViews)
                {
                    var name = SavedReportViews.NormalizeName(view.Name);
                    var reportLabel = SavedViewReportLabel(view.ReportTag);
                    all.Add(new AppCommand(
                        $"{SavedViewPalettePrefix}{view.Id:D}:{view.ReportTag}",
                        $"View: {name} ({reportLabel})",
                        ReportFormatting.DescribeSavedView(view),
                        CommandGroup.Reports,
                        CommandScope.Report,
                        null,
                        ["view", "saved", name, reportLabel, "report"],
                        true,
                        "savedview"));
                }
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                // Saved-view shortcuts are optional; the palette still opens.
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
        all.Add(new AppCommand(
            "action.about",
            "About The Book",
            "Utharam attribution, independence and licence",
            CommandGroup.Settings,
            CommandScope.Global,
            null,
            ["about", "utharam", "license", "licence", "version", "tally"],
            false,
            "action-about"));
        return all;
    }

    private async Task ExecutePaletteCommandAsync(AppCommand command)
    {
        if (command.Id.StartsWith(SavedViewPalettePrefix, StringComparison.Ordinal))
        {
            await OpenSavedViewFromPaletteAsync(command.Id[SavedViewPalettePrefix.Length..]);
            return;
        }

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
            case "action-about":
                await NavigateToAsync("About");
                return;
        }

        _dispatcher.Execute(command);
    }

    private static string DestinationLabel(string tag) => tag switch
    {
        "Home" => "Home",
        "Gateway" => "Gateway",
        "Dashboard" => "Dashboard",
        "Ratios" => "Ratio analysis",
        "Flows" => "Flows",
        "FlowDesigner" => "Design a flow",
        "Daybook" => "Daybook",
        "Ledger" => "Ledger",
        "SelectLedger" => "Select ledger",
        "Reports" => "Reports",
        "TrialBalance" => "Trial balance",
        "ProfitAndLoss" => "Profit & loss",
        "BalanceSheet" => "Balance sheet",
        "OpeningBalances" => "Opening balances",
        "Accounts" => "Chart of accounts",
        "Settings" => "Settings",
        "BookSettings" => "Book settings",
        "ManualJournal" => "New entry",
        "ReviewScan" => "Review scan",
        "CostCentres" => "Cost centres",
        "Currencies" => "Currencies",
        "NewLedger" => "New ledger",
        "AlterLedger" => "Alter ledger",
        "CostCentreReport" => "Cost Centre Summary",
        "BillOutstanding" => "Bill outstanding",
        "CompanyLibrary" => "Company library",
        "About" => "About The Book",
        _ => tag,
    };

    private async Task OpenSavedViewFromPaletteAsync(string payload)
    {
        if (_shell.Session is not { } session)
        {
            return;
        }

        var separator = payload.IndexOf(':');
        if (separator <= 0 || separator >= payload.Length - 1)
        {
            return;
        }

        if (!Guid.TryParse(payload[..separator], out var viewId))
        {
            return;
        }

        var reportTag = payload[(separator + 1)..];
        var navTag = SavedViewNavigationTag(reportTag);
        if (navTag is null)
        {
            return;
        }

        SavedReportView? view;
        try
        {
            var preferencesStore = AppHost.Services.GetRequiredService<ReportPreferencesStore>();
            var preferences = await preferencesStore.LoadAsync(session.Path);
            view = (preferences.SavedViews ?? []).FirstOrDefault(item =>
                item is not null &&
                item.Id == viewId &&
                string.Equals(item.ReportTag, reportTag, StringComparison.Ordinal));
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
        {
            await ShowMessageAsync("Saved view unavailable", "The saved view could not be loaded: " + exception.Message);
            return;
        }

        if (view is null)
        {
            await ShowMessageAsync("Saved view unavailable", "That saved view could not be found. It may have been deleted.");
            return;
        }

        await NavigateToAsync(navTag, view);
    }

    private static int SavedViewReportOrder(string reportTag) => reportTag switch
    {
        SavedReportViewTags.TrialBalance => 0,
        SavedReportViewTags.ProfitAndLoss => 1,
        SavedReportViewTags.BalanceSheet => 2,
        _ => 3,
    };

    private static string SavedViewReportLabel(string reportTag) => reportTag switch
    {
        SavedReportViewTags.TrialBalance => "Trial balance",
        SavedReportViewTags.ProfitAndLoss => "Profit & loss",
        SavedReportViewTags.BalanceSheet => "Balance sheet",
        _ => reportTag,
    };

    private static string? SavedViewNavigationTag(string reportTag) => reportTag switch
    {
        SavedReportViewTags.TrialBalance => "TrialBalance",
        SavedReportViewTags.ProfitAndLoss => "ProfitAndLoss",
        SavedReportViewTags.BalanceSheet => "BalanceSheet",
        _ => null,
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
            var viewModel = new BookSettingsViewModel(_shell);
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
            var viewModel = new BookSettingsViewModel(_shell);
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
        if (_exitDialogOpen || _commandPaletteOpen || _agentConsoleOpen || _shortcutSheetOpen || _auditNoteOpen || _featuresOpen)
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

    /// <summary>
    /// The Gateway owns plain-letter, arrow and Enter keys while it is showing,
    /// even when focus sits in the shell header after returning from a page.
    /// </summary>
    private void OnShellPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (HasOpenContentDialog())
        {
            return;
        }

        if (ContentFrame.Content is GatewayPage gateway && gateway.HandlePreviewKey(e))
        {
            e.Handled = true;
        }
    }

    private bool _escapeInProgress;

    private async void OnShellKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape)
        {
            return;
        }

        e.Handled = true;
        await HandleEscapeRequestAsync();
    }

    private async void OnShellEscapeAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        if (HasOpenContentDialog())
        {
            return;
        }

        args.Handled = true;
        await HandleEscapeRequestAsync();
    }

    private async Task HandleEscapeRequestAsync()
    {
        if (_escapeInProgress || HasOpenContentDialog())
        {
            return;
        }

        _escapeInProgress = true;
        try
        {
            await HandleEscapeAsync();
        }
        finally
        {
            await Task.Delay(60);
            _escapeInProgress = false;
        }
    }

    private async Task HandleEscapeAsync()
    {
        // A ContentDialog owns Escape; never steal it.
        if (HasOpenContentDialog())
        {
            return;
        }

        // Gateway always pops one panel, or asks for the exit prompt at the root.
        if (ContentFrame.Content is GatewayPage gateway)
        {
            gateway.GoBack();
            return;
        }

        // Familiar Dashboard \u2192 Gateway (whether or not there is a back entry).
        if (ContentFrame.Content is DashboardPage)
        {
            await NavigateToAsync("Gateway");
            return;
        }

        if (ContentFrame.Content is HomePage)
        {
            await ShowExitPromptAsync();
            return;
        }

        // Select Ledger is a Gateway side-step (D→A→L): Esc returns there
        // even when there is no back entry to pop to.
        if (ContentFrame.Content is SelectLedgerPage)
        {
            if (ContentFrame.CanGoBack)
            {
                ContentFrame.GoBack();
            }
            else
            {
                await NavigateToAsync("Gateway");
            }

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
        if (!_layout.Profile.IsBindingEnabled("F1"))
        {
            return;
        }

        args.Handled = true;
        await ShowShortcutCheatSheetAsync();
    }

    private async void OnCompanyLibraryAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (HasOpenContentDialog() || !_layout.Profile.IsBindingEnabled("F3"))
        {
            return;
        }

        args.Handled = true;
        await NavigateToAsync("CompanyLibrary");
    }

    private void OnPeriodAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (HasOpenContentDialog() || !_layout.Profile.IsBindingEnabled("Alt+F2"))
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

        var digit = sender.Key switch
        {
            VirtualKey.Number1 => 1,
            VirtualKey.Number2 => 2,
            VirtualKey.Number3 => 3,
            VirtualKey.Number4 => 4,
            VirtualKey.Number5 => 5,
            VirtualKey.Number6 => 6,
            VirtualKey.Number7 => 7,
            VirtualKey.Number8 => 8,
            _ => 0,
        };
        if (digit == 2)
        {
            if (!_layout.Profile.IsBindingEnabled("Alt+2") || !_shell.HasBook)
            {
                return;
            }

            args.Handled = true;
            CopyCurrentTransaction();
            return;
        }

        var tag = _layout.Profile.TryResolveRailTag(digit);
        if (tag is null || (!_shell.HasBook && tag is not ("Home" or "Settings")))
        {
            return;
        }

        args.Handled = true;
        await NavigateToAsync(tag);
    }

    /// <summary>Alt+2: duplicate the current transaction from a voucher, daybook row, or ledger row.</summary>
    private void CopyCurrentTransaction()
    {
        switch (ContentFrame.Content)
        {
            case VoucherDetailPage detail:
                detail.CopyCurrentVoucher();
                break;
            case DaybookPage daybook:
                daybook.CopySelectedVoucher();
                break;
            case LedgerPage ledger:
                ledger.CopySelectedVoucher();
                break;
        }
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
            var rows = _layout.Profile.ShortcutSheetRows
                .Where(row => (row.Keys is not ("F8" or "F9") || _shell.SalesPurchaseEnabled) &&
                    (row.Keys is not "Alt+C" || _shell.CostCentresEnabled) &&
                    (row.Keys is not "Alt+B" || _shell.BillByBillEnabled) &&
                    (_shell.HasBook || row.Keys != "F11"))
                .ToList();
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
