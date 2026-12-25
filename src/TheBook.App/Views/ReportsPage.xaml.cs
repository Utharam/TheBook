using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The Reports rail destination: a small hub linking the three financial reports.
/// Each report owns its own filters, totals, and export.
/// Keyboard: T opens Trial Balance, P opens Profit &amp; Loss, B opens Balance Sheet.
/// </summary>
public sealed partial class ReportsPage : Page, IFocusLanding, IShortcutHints
{
    private bool _loaded;

    public ReportsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _loaded = true;
    }

    public string ShortcutHints => "T Trial balance    P Profit & loss    B Balance sheet    Tab Choose report";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            TrialBalanceLink.Focus(FocusState.Keyboard);
        }
    }

    private void OnTrialBalanceClick(object sender, RoutedEventArgs args) => OpenTrialBalance();

    private void OnProfitAndLossClick(object sender, RoutedEventArgs args) => OpenProfitAndLoss();

    private void OnBalanceSheetClick(object sender, RoutedEventArgs args) => OpenBalanceSheet();

    private void OpenTrialBalance() => Frame?.Navigate(typeof(TrialBalancePage));

    private void OpenProfitAndLoss() => Frame?.Navigate(typeof(ProfitAndLossPage));

    private void OpenBalanceSheet() => Frame?.Navigate(typeof(BalanceSheetPage));

    private void OnTrialBalanceAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenTrialBalance();
    }

    private void OnProfitAndLossAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenProfitAndLoss();
    }

    private void OnBalanceSheetAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenBalanceSheet();
    }
}
