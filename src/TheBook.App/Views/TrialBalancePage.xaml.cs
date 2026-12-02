using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The Reports rail destination: the trial balance over the account tree with
/// opening / period / closing columns, group rollups, totals, and CSV/JSON
/// export. P&amp;L and Balance Sheet join the Reports section later.
/// </summary>
public sealed partial class TrialBalancePage : Page
{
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
        _viewModel.TreeRowsChanged += OnTreeRowsChanged;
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
            BalanceTable.SetRows(_viewModel.Roots ?? []));
}
