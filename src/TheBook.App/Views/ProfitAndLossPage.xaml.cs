using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The profit-and-loss report: revenue and expense rows over a date window, with
/// totals and CSV export. Keyboard drill-down matches the trial balance.
/// </summary>
public sealed partial class ProfitAndLossPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private const string MemoryKey = "Report.ProfitAndLoss";

    private static readonly TreeTableColumn[] Columns =
    [
        new() { Header = "Account", Width = new GridLength(1, GridUnitType.Star) },
        new() { Header = "Amount", Width = new GridLength(180), IsNumeric = true },
    ];

    private readonly ProfitAndLossViewModel _viewModel;

    public ProfitAndLossPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<ProfitAndLossViewModel>();
        DataContext = _viewModel;

        ProfitTable.Columns = Columns;
        ProfitTable.ToggleCommand = _viewModel.ToggleGroupCommand;
        ProfitTable.RowClicked += OnReportRowActivated;
        ProfitTable.RowActivated += OnReportRowActivated;
        ProfitTable.BulkExpandedChanged += _viewModel.SetAllExpanded;
        _viewModel.TreeRowsChanged += OnTreeRowsChanged;
    }

    public string ShortcutHints =>
        "↑ ↓ Select    Enter Open ledger    ← → Collapse / Expand    Alt+F1 Expand / collapse all    Ctrl+E Export    Alt+F2 Period";

    public void FocusPeriod() => PeriodFilter.FocusPreset();

    public void FocusOnEntered(NavigationMode mode)
    {
        if (!RestoreRememberedAccount(autoFocus: true))
        {
            ProfitTable.FocusList();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    private void OnTreeRowsChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            ProfitTable.SetRows(_viewModel.Roots ?? []);
            _ = RestoreRememberedAccount(autoFocus: true);
        });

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
            ProfitTable.SelectAndFocus(row);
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
            new LedgerNavigationRequest(accountId, start, end, "Profit & loss"));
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
        ProfitTable.ToggleExpandAll();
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
