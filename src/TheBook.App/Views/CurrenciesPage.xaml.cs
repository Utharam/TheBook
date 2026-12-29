using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Per-book currency master reached from Create → Currency. Lists the seeded
/// defaults and lets the user enable/disable non-base currencies or add custom ones.
/// </summary>
public sealed partial class CurrenciesPage : Page, IFocusLanding
{
    private readonly CurrenciesViewModel _viewModel;
    private bool _loaded;

    public CurrenciesPage()
    {
        InitializeComponent();
        _viewModel = new CurrenciesViewModel(AppHost.Services.GetRequiredService<ShellViewModel>());
        DataContext = _viewModel;
        Loaded += (_, _) => _loaded = true;
    }

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            _ = DispatcherQueue.TryEnqueue(() => NewCodeBox.Focus(FocusState.Keyboard));
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    private async void OnAddClick(object sender, RoutedEventArgs args) => await _viewModel.SaveNewAsync();

    private async void OnToggleClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is CurrencyRow row)
        {
            await _viewModel.ToggleEnabledAsync(row);
        }
    }
}
