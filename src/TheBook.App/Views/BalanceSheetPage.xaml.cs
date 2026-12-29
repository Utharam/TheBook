using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The balance-sheet report: assets, liabilities, and equity as of a chosen date,
/// with retained-earnings rows, totals, a balance badge, optional common-size
/// percentage of total assets, and exports. Keyboard drill-down matches the other
/// statements; Ctrl+F opens Find and sort, Esc clears/closes it, [ / ] step the
/// as-of date by month, quick presets jump to Today / last month end / last FY
/// end, F12 opens Configure and Esc closes it. Exports always include every
/// row and standard column; Configure shapes the screen.
/// </summary>
public sealed partial class BalanceSheetPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private const string MemoryKey = "Report.BalanceSheet";

    private static readonly GridLength ZeroWidth = new(0);
    private static readonly GridLength AccountWidth = new(1, GridUnitType.Star);
    private static readonly GridLength AmountWidth = new(180);
    private static readonly GridLength PercentWidth = new(88);

    private readonly BalanceSheetViewModel _viewModel;
    private bool _saveViewDialogOpen;
    private int _navigationGeneration;

    public BalanceSheetPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<BalanceSheetViewModel>();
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
        "Ctrl+F Find    [ ] Period    Ctrl+L Save view    F12 Configure    Ctrl+E Export    Alt+F2 As of";

    private static List<TreeTableColumn> BuildColumns(BalanceSheetViewModel viewModel)
    {
        var columns = new List<TreeTableColumn>
        {
            new() { Header = "Account", Width = AccountWidth },
            new() { Header = "Amount", Width = AmountWidth, IsNumeric = true },
        };
        if (viewModel.ShowCommonSize)
        {
            columns.Add(new() { Header = "% of Assets", Width = PercentWidth, IsNumeric = true });
        }

        return columns;
    }

    private List<TreeTableColumn> BuildColumns() => BuildColumns(_viewModel);

    private void ApplyFooterLayout()
    {
        SheetFooterGrid.ColumnDefinitions[2].Width =
            _viewModel.ShowCommonSize ? PercentWidth : ZeroWidth;
        var visibility = _viewModel.ShowCommonSize ? Visibility.Visible : Visibility.Collapsed;
        AssetsPercentFooterText.Visibility = visibility;
        LiabilitiesPercentFooterText.Visibility = visibility;
        EquityPercentFooterText.Visibility = visibility;
    }

    public void FocusPeriod() => AsOfBox.FocusInput();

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
                "Balance sheet",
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
        if (!_viewModel.TryGetRowAction(row, out var action))
        {
            return;
        }

        switch (action)
        {
            case BalanceSheetRowAction.OpenLedger:
                if (!_viewModel.RowAccounts.TryGetValue(row, out var accountId))
                {
                    return;
                }

                NavigationFocus.Remember(MemoryKey, accountId.ToString());
                var (start, end) = _viewModel.CurrentWindow;
                Frame?.Navigate(
                    typeof(LedgerPage),
                    new LedgerNavigationRequest(accountId, start, end, "Balance sheet"));
                break;

            case BalanceSheetRowAction.OpenProfitAndLoss:
                Frame?.Navigate(typeof(ProfitAndLossPage));
                break;
        }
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
        _ = _viewModel.StepAsOfAsync(key == ReportKeyInput.LeftBracketKey ? -1 : 1);
    }

    private async void OnAsOfTodayClick(object sender, RoutedEventArgs args) =>
        await _viewModel.GoToTodayAsync();

    private async void OnAsOfLastMonthClick(object sender, RoutedEventArgs args) =>
        await _viewModel.GoToEndOfLastMonthAsync();

    private async void OnAsOfLastFiscalYearClick(object sender, RoutedEventArgs args) =>
        await _viewModel.GoToLastFiscalYearEndAsync();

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
