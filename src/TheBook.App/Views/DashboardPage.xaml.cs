using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The Familiar-layout dashboard landing: totals, a six-month trend, largest
/// ledgers, three simple ratios, and recent entries. Esc is handled by the
/// shell, which returns to the Gateway from here.
/// </summary>
public sealed partial class DashboardPage : Page, IFocusLanding, IShortcutHints
{
    private readonly DashboardViewModel _viewModel;

    public DashboardPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<DashboardViewModel>();
        DataContext = _viewModel;
    }

    public string ShortcutHints => "F4\u2013F7 New entry    Esc Gateway    Alt+1 Dashboard    Alt+2 Flows    Alt+8 Settings";

    public void FocusOnEntered(NavigationMode mode) =>
        WriteEntryButton.Focus(FocusState.Keyboard);

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    private void OnRecentEntryClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is HomeRecentEntry entry)
        {
            _viewModel.OpenVoucher(entry);
        }
    }

    private void OnTopLedgerClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is DashboardTopLedgerRow row)
        {
            _viewModel.OpenLedger(row);
        }
    }
}
