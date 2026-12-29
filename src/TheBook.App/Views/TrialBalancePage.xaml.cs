using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook.Data;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The trial balance: opening / period / net / closing columns over the account
/// tree or flat ledger-wise list, group rollups, totals, and CSV/JSON export.
/// Reached from the Reports hub. Keyboard: arrows move rows, Space/Enter opens a
/// group or drills a leaf into its ledger, Right/Left expand/collapse,
/// Ctrl+] / Ctrl+[ and Alt+F1 expand/collapse all, Alt+L toggles Group-wise /
/// Ledger-wise, Ctrl+F opens Find and sort, Esc clears/closes it, [ / ] step
/// the period, F12 opens Configure, Ctrl+E opens the export menu.
/// Exports always include every row and standard column; Configure shapes the screen.
/// </summary>
public sealed partial class TrialBalancePage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private const string MemoryKey = "Report.TrialBalance";

    private static readonly GridLength ZeroWidth = new(0);
    private static readonly GridLength AccountWidth = new(1, GridUnitType.Star);
    private static readonly GridLength OpeningWidth = new(150);
    private static readonly GridLength MovementWidth = new(120);
    private static readonly GridLength NetWidth = new(130);
    private static readonly GridLength ClosingWidth = new(150);

    private readonly TrialBalanceViewModel _viewModel;
    private bool _saveViewDialogOpen;
    private int _navigationGeneration;

    public TrialBalancePage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<TrialBalanceViewModel>();
        DataContext = _viewModel;
        if (ConfigureButton.Flyout is Flyout { Content: FrameworkElement configurePanel })
        {
            configurePanel.DataContext = _viewModel;
        }

        WireSavedViews();
        BalanceTable.Columns = BuildColumns();
        ApplyFooterLayout();
        BalanceTable.ToggleCommand = _viewModel.ToggleGroupCommand;
        BalanceTable.RowClicked += OnReportRowActivated;
        BalanceTable.RowActivated += OnReportRowActivated;
        BalanceTable.BulkExpandedChanged += _viewModel.SetAllExpanded;
        _viewModel.TreeRowsChanged += OnTreeRowsChanged;
    }

    public string ShortcutHints =>
        "↑ ↓ Select    Enter Open ledger    ← → Collapse / Expand    Alt+F1 Expand / collapse all    " +
        "Alt+L Group / Ledger-wise    Ctrl+F Find    [ ] Period    Ctrl+L Save view    F12 Configure    Ctrl+E Export    Alt+F2 Period";

    private static List<TreeTableColumn> BuildColumns(TrialBalanceViewModel viewModel)
    {
        var columns = new List<TreeTableColumn>
        {
            new() { Header = "Account", Width = AccountWidth },
        };
        if (viewModel.ShowOpening)
        {
            columns.Add(new() { Header = "Opening", Width = OpeningWidth, IsNumeric = true });
        }
        if (viewModel.ShowPeriodDrCr)
        {
            columns.Add(new() { Header = "Debit", Width = MovementWidth, IsNumeric = true });
            columns.Add(new() { Header = "Credit", Width = MovementWidth, IsNumeric = true });
        }
        if (viewModel.ShowNet)
        {
            columns.Add(new() { Header = "Net (Dr / Cr)", Width = NetWidth, IsNumeric = true });
        }
        if (viewModel.ShowClosing)
        {
            columns.Add(new() { Header = "Closing", Width = ClosingWidth, IsNumeric = true });
        }

        return columns;
    }

    private List<TreeTableColumn> BuildColumns() => BuildColumns(_viewModel);

    private void ApplyFooterLayout()
    {
        var definitions = BalanceFooterGrid.ColumnDefinitions;
        definitions[1].Width = _viewModel.ShowOpening ? OpeningWidth : ZeroWidth;
        definitions[2].Width = _viewModel.ShowPeriodDrCr ? MovementWidth : ZeroWidth;
        definitions[3].Width = _viewModel.ShowPeriodDrCr ? MovementWidth : ZeroWidth;
        definitions[4].Width = _viewModel.ShowNet ? NetWidth : ZeroWidth;
        definitions[5].Width = _viewModel.ShowClosing ? ClosingWidth : ZeroWidth;

        OpeningFooterText.Visibility = _viewModel.ShowOpening ? Visibility.Visible : Visibility.Collapsed;
        DebitFooterText.Visibility = _viewModel.ShowPeriodDrCr ? Visibility.Visible : Visibility.Collapsed;
        CreditFooterText.Visibility = _viewModel.ShowPeriodDrCr ? Visibility.Visible : Visibility.Collapsed;
        NetFooterText.Visibility = _viewModel.ShowNet ? Visibility.Visible : Visibility.Collapsed;
        ClosingFooterText.Visibility = _viewModel.ShowClosing ? Visibility.Visible : Visibility.Collapsed;
    }

    public void FocusPeriod() => PeriodFilter.FocusPreset();

    public void FocusOnEntered(NavigationMode mode)
    {
        if (!RestoreRememberedAccount(autoFocus: true))
        {
            BalanceTable.FocusList();
        }
    }

    protected override async void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        var generation = ++_navigationGeneration;
        try
        {
            await _viewModel.LoadAsync();
            if (generation == _navigationGeneration &&
                ReferenceEquals(Frame?.Content, this) &&
                args.Parameter is SavedReportView view)
            {
                await _viewModel.ApplySavedViewAsync(view);
            }
        }
        catch (Exception exception)
        {
            _viewModel.ErrorText = "The report could not be loaded: " + exception.Message;
        }
    }

    // The view model rebuilds the rows after every load; re-seeding the table
    // keeps the persisted expansion state the builder already applied.
    private void OnTreeRowsChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            BalanceTable.Columns = BuildColumns();
            ApplyFooterLayout();
            BalanceTable.SetRows(_viewModel.Roots ?? []);
            if (!IsConfigureOpen && !IsViewsOpen && !_viewModel.IsFindBarOpen)
            {
                _ = RestoreRememberedAccount(autoFocus: true);
            }
        });

    private bool IsConfigureOpen =>
        ConfigureButton.Flyout is Flyout { IsOpen: true };

    private bool IsViewsOpen =>
        ViewsButton.Flyout is Flyout { IsOpen: true };

    private void WireSavedViews()
    {
        ViewsPanel.SetItems(_viewModel.SavedViews);
        _viewModel.SavedViewsChanged += OnSavedViewsChanged;
        if (ViewsButton.Flyout is Flyout flyout)
        {
            flyout.Opened += (_, _) => ViewsPanel.FocusInitialControl();
        }

        ViewsPanel.SaveCurrentRequested += () =>
        {
            HideViewsFlyout();
            _ = OpenSaveViewDialogAsync();
        };
        ViewsPanel.ApplyRequested += item =>
        {
            HideViewsFlyout();
            _ = _viewModel.ApplySavedViewAsync(item.View);
        };
        ViewsPanel.DeleteRequested += item =>
            _ = _viewModel.DeleteSavedViewAsync(item.Id);
        ViewsPanel.CloseRequested += HideViewsFlyout;
    }

    private void OnSavedViewsChanged() =>
        DispatcherQueue.TryEnqueue(() => ViewsPanel.SetItems(_viewModel.SavedViews));

    private void HideViewsFlyout()
    {
        if (ViewsButton.Flyout is Flyout { IsOpen: true } flyout)
        {
            flyout.Hide();
        }
    }

    private void OnSaveViewAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _ = OpenSaveViewDialogAsync();
    }

    private async Task OpenSaveViewDialogAsync()
    {
        if (_saveViewDialogOpen || !_viewModel.HasBook || XamlRoot is null)
        {
            return;
        }

        HideViewsFlyout();
        if (ConfigureButton.Flyout is Flyout { IsOpen: true } configureFlyout)
        {
            configureFlyout.Hide();
        }

        _saveViewDialogOpen = true;
        try
        {
            var name = await Dialogs.SaveReportViewDialog.ShowAsync(
                XamlRoot,
                "Trial balance",
                _viewModel.DescribeCurrentView(),
                _viewModel.SavedViewNames,
                _viewModel.IsSavedViewsAtCapacity);
            if (name is not null)
            {
                await _viewModel.SaveCurrentViewAsync(name);
            }
        }
        finally
        {
            _saveViewDialogOpen = false;
        }
    }

    /// <summary>Selects and focuses the account this page was drilled from, if any.</summary>
    private bool RestoreRememberedAccount(bool autoFocus)
    {
        if (NavigationFocus.RecallGuid(MemoryKey) is not Guid accountId)
        {
            return false;
        }

        var row = _viewModel.RowAccounts.FirstOrDefault(pair => pair.Value == accountId).Key;
        if (row is null)
        {
            return false;
        }

        if (autoFocus)
        {
            BalanceTable.SelectAndFocus(row);
        }

        return true;
    }

    private void OnReportRowActivated(TreeTableRow row)
    {
        if (row.IsGroup || !_viewModel.RowAccounts.TryGetValue(row, out var accountId))
        {
            return;
        }

        NavigationFocus.Remember(MemoryKey, accountId.ToString());
        var (start, end) = _viewModel.CurrentWindow;
        Frame?.Navigate(
            typeof(LedgerPage),
            new LedgerNavigationRequest(accountId, start, end, "Trial balance"));
    }

    private void OnFindAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _viewModel.IsFindBarOpen = true;
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            FindBox.Focus(FocusState.Keyboard);
            FindBox.SelectAll();
        });
    }

    private void OnFindBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && HandleFindEscape())
        {
            e.Handled = true;
        }
    }

    private bool HandleFindEscape()
    {
        if (!string.IsNullOrEmpty(_viewModel.FindText))
        {
            _viewModel.FindText = string.Empty;
            return true;
        }

        if (_viewModel.IsFindBarOpen)
        {
            _viewModel.CloseFind();
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                BalanceTable.FocusList());
            return true;
        }

        return false;
    }

    private void OnPagePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || ReportKeyInput.IsControlOrAltDown())
        {
            return;
        }

        var key = (int)e.Key;
        if (key is not (ReportKeyInput.LeftBracketKey or ReportKeyInput.RightBracketKey))
        {
            return;
        }

        if (ReportKeyInput.IsTextEntryFocused(XamlRoot))
        {
            return;
        }

        e.Handled = true;
        _viewModel.StepPeriod(key == ReportKeyInput.LeftBracketKey ? -1 : 1);
    }

    private void OnExportAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (!_viewModel.IsExportEnabled || ExportButton.Flyout is null || ExportButton.Flyout.IsOpen)
        {
            return;
        }

        ExportButton.Flyout.ShowAt(ExportButton);
    }

    private void OnToggleExpandAllAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        BalanceTable.ToggleExpandAll();
    }

    private void OnToggleLedgerWiseAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _viewModel.ToggleLedgerWise();
    }

    private void OnConfigureAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ToggleConfigure();
    }

    private void OnEscapeAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewsButton.Flyout is Flyout { IsOpen: true } viewsFlyout)
        {
            viewsFlyout.Hide();
            args.Handled = true;
            return;
        }

        if (ConfigureButton.Flyout is Flyout { IsOpen: true } flyout)
        {
            flyout.Hide();
            args.Handled = true;
            return;
        }

        if (HandleFindEscape())
        {
            args.Handled = true;
        }
    }

    private void ToggleConfigure()
    {
        if (ConfigureButton.Flyout is not Flyout flyout)
        {
            return;
        }

        if (flyout.IsOpen)
        {
            flyout.Hide();
            return;
        }

        flyout.ShowAt(ConfigureButton);
    }

    private void OnConfigurePanelKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape &&
            ConfigureButton.Flyout is Flyout flyout)
        {
            flyout.Hide();
            e.Handled = true;
        }
    }

    private void OnAllReportsClick(object sender, RoutedEventArgs args)
    {
        if (Frame is not null && Frame.BackStack.Count > 0 &&
            Frame.BackStack[^1].SourcePageType == typeof(ReportsPage))
        {
            Frame.GoBack();
        }
        else
        {
            Frame?.Navigate(typeof(ReportsPage));
        }
    }
}
