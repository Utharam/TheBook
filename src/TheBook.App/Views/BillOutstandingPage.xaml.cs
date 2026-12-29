using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Reports — Bill Outstanding. Shows receivables/payables bills, On Account
/// balances, and ageing buckets as of a chosen date. Keyboard: Alt+F2 focuses
/// the As of date, Ctrl+E exports CSV, and the shell handles Esc back.
/// </summary>
public sealed partial class BillOutstandingPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private readonly BillOutstandingViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _loaded;

    public BillOutstandingPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new BillOutstandingViewModel(_shell);
        DataContext = _viewModel;
        Loaded += (_, _) => _loaded = true;
    }

    public string ShortcutHints => _viewModel.IsBillByBillEnabled
        ? "Alt+F2 As of date    Ctrl+E Export CSV    Esc Back    Tab Move"
        : "Esc Back    Tab Move";

    public void FocusPeriod() => AsOfBox.FocusInput();

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            RefreshButton.Focus(FocusState.Keyboard);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs args)
    {
        base.OnNavigatedFrom(args);
        _viewModel.Detach();
    }

    private void OnExportAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.ExportCsvCommand.CanExecute(null))
        {
            _viewModel.ExportCsvCommand.Execute(null);
        }
    }

    private void OnFeaturesClick(object sender, RoutedEventArgs args) => _shell.RequestFeatures();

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
