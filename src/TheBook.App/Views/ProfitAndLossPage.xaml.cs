using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The profit-and-loss report: revenue and expense rows over a date window, with
/// totals and CSV export.
/// </summary>
public sealed partial class ProfitAndLossPage : Page
{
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
            ProfitTable.SetRows(_viewModel.Roots ?? []));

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
