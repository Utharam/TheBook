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
/// The trial balance: opening / period / net / closing columns over the account
/// tree or flat ledger-wise list, group rollups, totals, and CSV/JSON export.
/// Reached from the Reports hub. Keyboard: arrows move rows, Space/Enter opens a
/// group or drills a leaf into its ledger, Right/Left expand/collapse,
/// Ctrl+] / Ctrl+[ and Alt+F1 expand/collapse all, Alt+L toggles Group-wise /
/// Ledger-wise, F12 opens Configure, Esc closes it, Ctrl+E opens the export menu.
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

    public TrialBalancePage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<TrialBalanceViewModel>();
        DataContext = _viewModel;
        if (ConfigureButton.Flyout is Flyout { Content: FrameworkElement configurePanel })
        {
            configurePanel.DataContext = _viewModel;
        }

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
        "Alt+L Group / Ledger-wise    F12 Configure    Ctrl+E Export    Alt+F2 Period";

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
            BalanceTable.Columns = BuildColumns();
            ApplyFooterLayout();
            BalanceTable.SetRows(_viewModel.Roots ?? []);
            if (!IsConfigureOpen)
            {
                _ = RestoreRememberedAccount(autoFocus: true);
            }
        });

    private bool IsConfigureOpen =>
        ConfigureButton.Flyout is Flyout { IsOpen: true };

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
        if (ConfigureButton.Flyout is Flyout { IsOpen: true } flyout)
        {
            flyout.Hide();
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
