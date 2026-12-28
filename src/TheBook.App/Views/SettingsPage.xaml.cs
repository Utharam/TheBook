using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The app Settings page: per-user appearance (theme and layout) and a link to
/// the open book's settings.
/// </summary>
public sealed partial class SettingsPage : Page
{
    private const string BookSettingsHintOpen =
        "Settings for the open book — its name, legal name, currency, decimal places, " +
        "fiscal year, book file path, and backup, share, import, and export actions — are " +
        "stored in the book's .ledger file. Appearance below is saved for this user on this " +
        "device, not in the book.";

    private const string BookSettingsHintClosed =
        "Open a book to manage its settings — name, legal name, currency, decimal places, " +
        "fiscal year, book file path, and backup, share, import, and export. Those book " +
        "settings live in the .ledger file; appearance below is saved for this user on this " +
        "device, not in the book.";

    private readonly SettingsViewModel _viewModel;

    public SettingsPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<SettingsViewModel>();
    }

    protected override async void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await _viewModel.LoadAsync();

        BookSettingsHint.Text = _viewModel.IsBookOpen ? BookSettingsHintOpen : BookSettingsHintClosed;
        OpenBookSettingsButton.Visibility = _viewModel.IsBookOpen
            ? Visibility.Visible
            : Visibility.Collapsed;

        var index = _viewModel.SelectedTheme switch
        {
            AppTheme.Light => 0,
            AppTheme.Dark => 1,
            _ => 2,
        };
        if (ThemePicker.SelectedIndex != index)
        {
            ThemePicker.SelectedIndex = index;
        }

        var layoutIndex = _viewModel.SelectedLayout == AppLayout.Familiar ? 1 : 0;
        if (LayoutPicker.SelectedIndex != layoutIndex)
        {
            LayoutPicker.SelectedIndex = layoutIndex;
        }
    }

    private void OnOpenBookSettingsClick(object sender, RoutedEventArgs args) =>
        _viewModel.OpenBookSettings();

    private async void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ThemePicker.SelectedIndex is not (0 or 1 or 2))
        {
            return;
        }

        var theme = ThemePicker.SelectedIndex switch
        {
            0 => AppTheme.Light,
            1 => AppTheme.Dark,
            _ => AppTheme.System,
        };

        if (theme != _viewModel.SelectedTheme)
        {
            await _viewModel.SetThemeAsync(theme);
        }
    }

    private async void OnLayoutSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (LayoutPicker.SelectedIndex is not (0 or 1))
        {
            return;
        }

        var layout = LayoutPicker.SelectedIndex == 1 ? AppLayout.Familiar : AppLayout.Utharam;

        if (layout != _viewModel.SelectedLayout)
        {
            await _viewModel.SetLayoutAsync(layout);
        }
    }
}
