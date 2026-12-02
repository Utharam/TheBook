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
/// The ledger: the account tree on the left, the statement of the selected
/// account on the right with opening/running/closing balances. A row click
/// opens that voucher's detail page.
/// </summary>
public sealed partial class LedgerPage : Page
{
    private static readonly TreeTableColumn[] Columns =
    [
        new() { Header = "Date", Width = new GridLength(90) },
        new() { Header = "Type", Width = new GridLength(80) },
        new() { Header = "Number", Width = new GridLength(110) },
        new() { Header = "Narration", Width = new GridLength(1, GridUnitType.Star) },
        new() { Header = "Debit", Width = new GridLength(95), IsNumeric = true },
        new() { Header = "Credit", Width = new GridLength(95), IsNumeric = true },
        new() { Header = "Balance", Width = new GridLength(120), IsNumeric = true },
    ];

    private readonly LedgerViewModel _viewModel;

    public LedgerPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<LedgerViewModel>();
        DataContext = _viewModel;

        StatementTable.Columns = Columns;
        StatementTable.RowClicked += OnStatementRowClicked;
        _viewModel.StatementChanged += OnStatementChanged;
        _viewModel.VoucherRequested += voucherId => Frame.Navigate(typeof(VoucherDetailPage), voucherId);
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    private void OnStatementChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_viewModel.StatementRoots is { Count: > 0 } rows)
            {
                StatementTable.SetRows(rows);
            }
            else
            {
                StatementTable.SetRows([]);
            }
        });

    private void OnStatementRowClicked(TreeTableRow row) =>
        _viewModel.OpenVoucher(row);
}
