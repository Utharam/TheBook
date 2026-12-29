using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Reports — Cost Centre Summary. Keyboard: Ctrl+E exports CSV, Alt+F2
/// focuses the From date, and the shell handles Esc back.
/// </summary>
public sealed partial class CostCentreReportPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private readonly CostCentreReportViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _loaded;

    public CostCentreReportPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new CostCentreReportViewModel(_shell);
        DataContext = _viewModel;
        Loaded += (_, _) => _loaded = true;
    }

    public string ShortcutHints => _viewModel.IsCostCentresEnabled
        ? "Alt+F2 From date    Ctrl+E Export CSV    Esc Back    Tab Move"
        : "Esc Back    Tab Move";

    public void FocusPeriod() => FromBox.FocusInput();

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
        _viewModel.AttachFeatures();
        _ = _viewModel.LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs args)
    {
        _viewModel.DetachFeatures();
        base.OnNavigatedFrom(args);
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
