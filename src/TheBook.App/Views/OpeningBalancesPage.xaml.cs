using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The canonical batch editor. Navigation may carry a focused account id from
/// the first-run prompt (null), the rail, or a COA account action (a Guid).
/// </summary>
public sealed partial class OpeningBalancesPage : Page
{
    private readonly OpeningBalancesViewModel _viewModel;

    public OpeningBalancesPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<OpeningBalancesViewModel>();
        DataContext = _viewModel;
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);

        Guid? focus = args.Parameter is Guid id ? id : null;
        _ = OpenAsync(focus);
    }

    private async Task OpenAsync(Guid? focus)
    {
        await _viewModel.OpenAsync(focus);

        var focused = _viewModel.Rows.FirstOrDefault(row => row.IsFocused);
        if (focused is not null)
        {
            RowsList.ScrollIntoView(focused);
        }
    }
}
