using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The book home: a single quiet sheet with the accounting equation, the
/// current fiscal year's summaries, live report contents, and recent entries.
/// Navigation is routed through the shell so the rail stays in sync.
/// </summary>
public sealed partial class HomePage : Page, IFocusLanding, IShortcutHints
{
    private readonly HomeViewModel _viewModel;
    private readonly LayoutService _layout;
    private bool? _isNarrowEquation;

    public HomePage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<HomeViewModel>();
        _layout = AppHost.Services.GetRequiredService<LayoutService>();
        DataContext = _viewModel;

        Loaded += (_, _) => UpdateEquationLayout();
        SizeChanged += (_, _) => UpdateEquationLayout();
    }

    public string ShortcutHints =>
        _layout.Current == AppLayout.Familiar
            ? "F4 Contra    F5 Payment    F6 Receipt    F7 Journal    Alt+G Go to    F1 Keys"
            : "Tab Move    Enter Open    Alt+1 Home    F7 New journal";

    public void FocusOnEntered(NavigationMode mode)
    {
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            var target = _layout.Current == AppLayout.Familiar
                ? FamiliarEntryButton
                : WriteEntryButton;
            target.Focus(FocusState.Keyboard);
        });
    }

    /// <summary>
    /// Stacks the hero equation below 900 effective pixels of sheet width
    /// (the content area after the rail). AdaptiveTrigger does not observe this
    /// desktop window's size, so the layout is chosen here.
    /// </summary>
    private void UpdateEquationLayout()
    {
        // A ScrollViewer measures its content freely; cap the sheet explicitly
        // so the right padding survives when the page is narrower than 1040.
        var sheetWidth = ActualWidth > 0 ? Math.Min(1040, ActualWidth) : 0;
        if (ActualWidth > 0)
        {
            ContentSheet.Width = sheetWidth;
        }

        var isNarrow = sheetWidth < 900;
        if (_isNarrowEquation == isNarrow)
        {
            return;
        }

        _isNarrowEquation = isNarrow;

        if (isNarrow)
        {
            Grid.SetRow(AssetsBlock, 0);
            Grid.SetColumn(AssetsBlock, 0);
            Grid.SetColumnSpan(AssetsBlock, 5);
            AssetsBlock.Margin = new Thickness(0, 0, 0, 20);
            Grid.SetRow(LiabilitiesBlock, 1);
            Grid.SetColumn(LiabilitiesBlock, 0);
            Grid.SetColumnSpan(LiabilitiesBlock, 5);
            LiabilitiesBlock.Margin = new Thickness(0, 0, 0, 20);
            Grid.SetRow(EquityBlock, 2);
            Grid.SetColumn(EquityBlock, 0);
            Grid.SetColumnSpan(EquityBlock, 5);
            EquityBlock.Margin = new Thickness(0);
            OperatorEquals.Visibility = Visibility.Collapsed;
            OperatorPlus.Visibility = Visibility.Collapsed;
        }
        else
        {
            Grid.SetRow(AssetsBlock, 0);
            Grid.SetColumn(AssetsBlock, 0);
            Grid.SetColumnSpan(AssetsBlock, 1);
            AssetsBlock.Margin = new Thickness(0);
            Grid.SetRow(LiabilitiesBlock, 0);
            Grid.SetColumn(LiabilitiesBlock, 2);
            Grid.SetColumnSpan(LiabilitiesBlock, 1);
            LiabilitiesBlock.Margin = new Thickness(0);
            Grid.SetRow(EquityBlock, 0);
            Grid.SetColumn(EquityBlock, 4);
            Grid.SetColumnSpan(EquityBlock, 1);
            EquityBlock.Margin = new Thickness(0);
            OperatorEquals.Visibility = Visibility.Visible;
            OperatorPlus.Visibility = Visibility.Visible;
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
        _viewModel.Dispose();
    }

    private void OnGatewayCommandClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is LayoutGatewayCommand command)
        {
            _viewModel.OpenGatewayCommand(command);
        }
    }

    private void OnRecentEntryClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is HomeRecentEntry entry)
        {
            _viewModel.OpenVoucher(entry);
        }
    }
}
