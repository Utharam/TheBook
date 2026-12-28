using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Data;
using TheBook.Reports;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Reports — Ratio analysis: totals-based ratios and chart-dependent detail
/// ratios as readable cards, with unavailable ratios listed honestly instead
/// of showing meaningless zeroes. Keyboard: Ctrl+R refreshes, Alt+F2 focuses
/// the period, and the shell handles Esc back.
/// </summary>
public sealed partial class RatioAnalysisPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private readonly RatioAnalysisViewModel _viewModel;
    private bool _loaded;

    public RatioAnalysisPage()
    {
        InitializeComponent();

        var shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        var preferences = AppHost.Services.GetRequiredService<ReportPreferencesStore>();
        _viewModel = new RatioAnalysisViewModel(shell, preferences, new RatioAnalysisService());
        DataContext = _viewModel;
        Loaded += (_, _) => _loaded = true;
    }

    public string ShortcutHints => "Alt+F2 Period    Ctrl+R Refresh    Esc Back    Tab Move";

    public void FocusPeriod() => PeriodFilter.FocusPreset();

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

    private void OnRefreshAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.IsRefreshEnabled)
        {
            _viewModel.RefreshCommand.Execute(null);
        }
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
