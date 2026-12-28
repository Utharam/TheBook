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
/// The trial balance: opening / period / closing columns over the account tree,
/// group rollups, totals, and CSV/JSON export. Reached from the Reports hub.
/// Keyboard: arrows move rows, Space/Enter opens a group or drills a leaf into
/// its ledger, Right/Left expand/collapse, Ctrl+] / Ctrl+[ and Alt+F1
/// expand/collapse all, Ctrl+E opens the export menu.
/// </summary>
public sealed partial class TrialBalancePage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private const string MemoryKey = "Report.TrialBalance";

    private static readonly TreeTableColumn[] Columns =
    [
        new() { Header = "Account", Width = new GridLength(1, GridUnitType.Star) },
        new() { Header = "Opening", Width = new GridLength(150), IsNumeric = true },
        new() { Header = "Debit", Width = new GridLength(120), IsNumeric = true },
        new() { Header = "Credit", Width = new GridLength(120), IsNumeric = true },
        new() { Header = "Closing", Width = new GridLength(150), IsNumeric = true },
    ];

    private readonly TrialBalanceViewModel _viewModel;

    public TrialBalancePage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<TrialBalanceViewModel>();
        DataContext = _viewModel;

        BalanceTable.Columns = Columns;
        BalanceTable.ToggleCommand = _viewModel.ToggleGroupCommand;
        BalanceTable.RowClicked += OnReportRowActivated;
        BalanceTable.RowActivated += OnReportRowActivated;
        BalanceTable.BulkExpandedChanged += _viewModel.SetAllExpanded;
        _viewModel.TreeRowsChanged += OnTreeRowsChanged;
    }

    public string ShortcutHints =>
        "↑ ↓ Select    Enter Open ledger    ← → Collapse / Expand    Alt+F1 Expand / collapse all    Ctrl+E Export    Alt+F2 Period";

    public void FocusPeriod() => PeriodFilter.FocusPreset();

    public void FocusOnEntered(NavigationMode mode)
    {
        if (!RestoreRememberedAccount(autoFocus: true))
        {
            BalanceTable.FocusList();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    // The view model rebuilds the rows after every load; re-seeding the table
    // keeps the persisted expansion state the builder already applied.
    private void OnTreeRowsChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            BalanceTable.SetRows(_viewModel.Roots ?? []);
            _ = RestoreRememberedAccount(autoFocus: true);
        });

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
