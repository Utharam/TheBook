using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The daybook: date window with presets, voucher-type filter, case-insensitive
/// search, rows grouped by date with expandable voucher lines, and
/// click-through to the voucher detail page.
/// </summary>
public sealed partial class DaybookPage : Page
{
    private readonly DaybookViewModel _viewModel;

    public DaybookPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<DaybookViewModel>();
        DataContext = _viewModel;
        _viewModel.VoucherRequested += voucherId => Frame.Navigate(typeof(VoucherDetailPage), voucherId);
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    private void OnToggleLines(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is DaybookVoucherRow row)
        {
            _viewModel.ToggleLines(row);
        }
    }

    private void OnOpenVoucher(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is DaybookVoucherRow row)
        {
            _viewModel.OpenVoucher(row);
        }
    }
}

/// <summary>Picks the row template: day header, voucher, or expanded line.</summary>
public sealed class DaybookRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? HeaderTemplate { get; set; }

    public DataTemplate? VoucherTemplate { get; set; }

    public DataTemplate? LineTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => Select(item);

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => Select(item);

    private DataTemplate? Select(object item) => item switch
    {
        DaybookHeaderRow => HeaderTemplate,
        DaybookVoucherRow => VoucherTemplate,
        DaybookLineRow => LineTemplate,
        _ => null,
    };
}
