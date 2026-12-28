using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Data.ImportExport;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The Settings page: identity, locked core properties, appearance, backup,
/// share, CSV import, JSON export, and Tally XML export.
/// </summary>
public sealed partial class SettingsPage : Page
{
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

        BookPathText.Text = _viewModel.BookPath;
        BookNameBox.Text = _viewModel.BookName;
        LegalNameBox.Text = _viewModel.LegalName;
        CurrencyBox.Text = _viewModel.Currency;
        DecimalPlacesBox.Text = _viewModel.DecimalPlaces;
        FiscalYearStartBox.Text = _viewModel.FiscalYearStartMonth;
        BooksStartDateBox.Text = _viewModel.BooksStartDate;

        LockHint.Text = _viewModel.LockExplanation;
        CurrencyBox.IsReadOnly = _viewModel.IsCoreLocked;
        DecimalPlacesBox.IsReadOnly = _viewModel.IsCoreLocked;
        FiscalYearStartBox.IsReadOnly = _viewModel.IsCoreLocked;
        BooksStartDateBox.IsReadOnly = _viewModel.IsCoreLocked;
        SaveCoreButton.IsEnabled = _viewModel.CanSaveCore;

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

    private async void OnSaveNameClick(object sender, RoutedEventArgs args)
    {
        _viewModel.BookName = BookNameBox.Text;
        _viewModel.LegalName = LegalNameBox.Text;
        await _viewModel.SaveIdentityAsync();
        ShowStatus();
    }

    private async void OnSavePropertiesClick(object sender, RoutedEventArgs args)
    {
        _viewModel.Currency = CurrencyBox.Text;
        _viewModel.DecimalPlaces = DecimalPlacesBox.Text;
        _viewModel.FiscalYearStartMonth = FiscalYearStartBox.Text;
        _viewModel.BooksStartDate = BooksStartDateBox.Text;
        await _viewModel.SaveCoreAsync();
        await LoadAsync();
        ShowStatus();
    }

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

    private async void OnBackupClick(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.IsBookOpen)
        {
            return;
        }

        try
        {
            var destination = await FileDialogs.PickSaveAsync("book-backup", "The Book files", ".ledger");
            if (destination is null)
            {
                return;
            }

            await _viewModel.BackupAsync(destination);
        }
        catch (Exception exception)
        {
            _viewModel.StatusText = $"The backup failed: {exception.Message}";
            _viewModel.HasError = true;
        }

        ShowStatus();
    }

    private async void OnShareClick(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.IsBookOpen)
        {
            return;
        }

        try
        {
            var destination = await FileDialogs.PickSaveAsync("book-copy", "The Book files", ".ledger");
            if (destination is null)
            {
                return;
            }

            await _viewModel.ShareAsync(destination);
        }
        catch (Exception exception)
        {
            _viewModel.StatusText = $"The copy failed: {exception.Message}";
            _viewModel.HasError = true;
        }

        ShowStatus();
    }

    private async void OnImportAccountsClick(object sender, RoutedEventArgs args)
    {
        await ImportAsync(_viewModel.ImportChartOfAccountsAsync);
    }

    private async void OnImportOpeningClick(object sender, RoutedEventArgs args)
    {
        await ImportAsync(_viewModel.ImportOpeningBalancesAsync);
    }

    private async void OnExportJsonClick(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.IsBookOpen)
        {
            return;
        }

        try
        {
            var destination = await FileDialogs.PickSaveAsync("book-export", "JSON files", ".json");
            if (destination is null)
            {
                return;
            }

            await using var output = File.Create(destination);
            await _viewModel.ExportJsonAsync(output);
        }
        catch (Exception exception)
        {
            _viewModel.StatusText = $"The export failed: {exception.Message}";
            _viewModel.HasError = true;
        }

        ShowStatus();
    }

    private async void OnExportTallyClick(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.IsBookOpen)
        {
            return;
        }

        try
        {
            var plan = await _viewModel.BuildTallyExportPlanAsync();
            var dialog = new TallyExportDialog(plan)
            {
                XamlRoot = XamlRoot,
            };
            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary || dialog.SelectedFolder is not { } folder)
            {
                return;
            }

            await _viewModel.ExportTallyAsync(plan, folder);
        }
        catch (Exception exception)
        {
            _viewModel.StatusText = $"The export failed: {exception.Message}";
            _viewModel.HasError = true;
        }

        ShowStatus();
    }

    private async Task ImportAsync(Func<Stream, Task<CsvImportResult>> import)
    {
        if (!_viewModel.IsBookOpen)
        {
            return;
        }

        try
        {
            var source = await FileDialogs.PickOpenAsync("CSV files", ".csv");
            if (source is null)
            {
                return;
            }

            await using var stream = File.OpenRead(source);
            var result = await import(stream);
            if (result.Success)
            {
                // An opening-balance import may have just locked the core
                // properties; reload the lock state and fields.
                await LoadAsync();
            }
        }
        catch (Exception exception)
        {
            _viewModel.StatusText = $"The import failed: {exception.Message}";
            _viewModel.HasError = true;
        }

        ShowStatus();
    }

    private void ShowStatus()
    {
        if (!_viewModel.HasError && _viewModel.StatusText.Length == 0)
        {
            Status.IsOpen = false;
            return;
        }

        Status.IsOpen = true;
        Status.IsClosable = true;
        Status.Severity = _viewModel.HasError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
        Status.Message = _viewModel.StatusText;
    }
}
