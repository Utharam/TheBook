using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Cost-centre masters (categories and centres). Reachable from Book
/// Settings, the Go To palette (costcentres.manage), and the shell tag
/// "CostCentres". When the F11 Cost Centres feature is off the page is
/// read-only with an enable prompt — masters and history are preserved.
/// The shell handles Esc/back.
/// </summary>
public sealed partial class CostCentresPage : Page, IFocusLanding
{
    private readonly CostCentresViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _loaded;

    public CostCentresPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new CostCentresViewModel(_shell);
        DataContext = _viewModel;
        Loaded += (_, _) => _loaded = true;
    }

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            _ = DispatcherQueue.TryEnqueue(() => NewCategoryBox.Focus(FocusState.Keyboard));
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

    private void OnFeaturesClick(object sender, RoutedEventArgs args) => _shell.RequestFeatures();
}
