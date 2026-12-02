using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TheBook_App.Views;

/// <summary>
/// The Reports rail destination: a small hub linking the three financial reports.
/// Each report owns its own filters, totals, and export.
/// </summary>
public sealed partial class ReportsPage : Page
{
    public ReportsPage()
    {
        InitializeComponent();
    }

    private void OnTrialBalanceClick(object sender, RoutedEventArgs args) =>
        Frame?.Navigate(typeof(TrialBalancePage));

    private void OnProfitAndLossClick(object sender, RoutedEventArgs args) =>
        Frame?.Navigate(typeof(ProfitAndLossPage));

    private void OnBalanceSheetClick(object sender, RoutedEventArgs args) =>
        Frame?.Navigate(typeof(BalanceSheetPage));
}
