using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The Reports rail destination: a small hub linking the financial reports.
/// Each report owns its own filters, totals, and export.
/// Keyboard: T opens Trial Balance, P opens Profit &amp; Loss, B opens Balance Sheet,
/// R opens Ratio Analysis, S opens Review Scan, C opens Cost Centre Summary.
/// </summary>
public sealed partial class ReportsPage : Page, IFocusLanding, IShortcutHints
{
    private readonly ShellViewModel _shell;
    private bool _loaded;

    public ReportsPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        Loaded += (_, _) => _loaded = true;
    }

    public string ShortcutHints => _shell.CostCentresEnabled
        ? "T Trial balance    P Profit & loss    B Balance sheet    R Ratio analysis    S Review scan    C Cost centre summary    Tab Choose report"
        : "T Trial balance    P Profit & loss    B Balance sheet    R Ratio analysis    S Review scan    Tab Choose report";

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

    private void OnRatioAnalysisClick(object sender, RoutedEventArgs args) => OpenRatioAnalysis();

    private void OnReviewScanClick(object sender, RoutedEventArgs args) => OpenReviewScan();

    private void OnCostCentreReportClick(object sender, RoutedEventArgs args) => OpenCostCentreReport();

    private void OpenTrialBalance() => Frame?.Navigate(typeof(TrialBalancePage));

    private void OpenProfitAndLoss() => Frame?.Navigate(typeof(ProfitAndLossPage));

    private void OpenBalanceSheet() => Frame?.Navigate(typeof(BalanceSheetPage));

    private void OpenRatioAnalysis() => Frame?.Navigate(typeof(RatioAnalysisPage));

    private void OpenReviewScan() => Frame?.Navigate(typeof(ReviewScanPage));

    private void OpenCostCentreReport() => Frame?.Navigate(typeof(CostCentreReportPage));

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

    private void OnRatioAnalysisAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenRatioAnalysis();
    }

    private void OnReviewScanAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenReviewScan();
    }

    private void OnCostCentreReportAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenCostCentreReport();
    }
}
