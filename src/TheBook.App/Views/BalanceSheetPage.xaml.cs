using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The balance-sheet report: assets, liabilities, and equity as of a chosen date,
/// with retained-earnings rows, totals, a balance badge, and CSV export.
/// Keyboard drill-down matches the other statements.
/// </summary>
public sealed partial class BalanceSheetPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private const string MemoryKey = "Report.BalanceSheet";

    private static readonly TreeTableColumn[] Columns =
    [
        new() { Header = "Account", Width = new GridLength(1, GridUnitType.Star) },
        new() { Header = "Amount", Width = new GridLength(180), IsNumeric = true },
    ];

    private readonly BalanceSheetViewModel _viewModel;

    public BalanceSheetPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<BalanceSheetViewModel>();
        DataContext = _viewModel;

        BalanceTable.Columns = Columns;
        BalanceTable.ToggleCommand = _viewModel.ToggleGroupCommand;
        BalanceTable.RowClicked += OnReportRowActivated;
        BalanceTable.RowActivated += OnReportRowActivated;
        _viewModel.TreeRowsChanged += OnTreeRowsChanged;
    }

    public string ShortcutHints =>
        "↑ ↓ Select    Enter Open ledger    ← → Collapse / Expand    Ctrl+] / Ctrl+[ All    Alt+F2 As of";

    public void FocusPeriod() => AsOfBox.FocusInput();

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

    private void OnTreeRowsChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            BalanceTable.SetRows(_viewModel.Roots ?? []);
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
            new LedgerNavigationRequest(accountId, start, end, "Balance sheet"));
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
