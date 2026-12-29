using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Data.ImportExport;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;

namespace TheBook_App.Views;

/// <summary>
/// The Book settings page: identity, locked core properties, backup, share,
/// CSV import, JSON export, and Tally XML export for the open book.
/// </summary>
public sealed partial class BookSettingsPage : Page
{
    private readonly BookSettingsViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _featuresListenerAttached;

    public BookSettingsPage()
    {
        InitializeComponent();

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new BookSettingsViewModel(_shell);
        DataContext = _viewModel;
        _viewModel.AddGeneralNoteRequested += OnAddGeneralNoteRequested;
    }

    protected override async void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        if (!_featuresListenerAttached)
        {
            _shell.FeaturesChanged += OnShellFeaturesChanged;
            _featuresListenerAttached = true;
        }

        await LoadAsync();
        if (args.Parameter is string parameter &&
            string.Equals(parameter, "AuditLog", StringComparison.Ordinal))
        {
            AuditLogPivot.SelectedIndex = 0;
            _ = DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    AuditLogSection.StartBringIntoView();
                }
                catch (InvalidOperationException)
                {
                    // The section may not be laid out yet when the book is unchanged.
                }
            });
        }
    }

    protected override void OnNavigatedFrom(Microsoft.UI.Xaml.Navigation.NavigationEventArgs args)
    {
        if (_featuresListenerAttached)
        {
            _shell.FeaturesChanged -= OnShellFeaturesChanged;
            _featuresListenerAttached = false;
        }

        base.OnNavigatedFrom(args);
    }

    private void OnShellFeaturesChanged() => _ = DispatcherQueue.TryEnqueue(async () =>
    {
        if (_shell.Session is null)
        {
            return;
        }

        _viewModel.StatusText = "Book features saved.";
        _viewModel.HasError = false;
        await LoadAsync();
        ShowStatus();
    });

    private async Task<TheBook.Core.Audit.AuditNote?> OnAddGeneralNoteRequested()
    {
        if (XamlRoot is null || _shell.Session is null)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(DateTime.Now);
        return await AuditNoteDialog.ShowAsync(XamlRoot, _shell.Session, today);
    }

    private void OnFeaturesClick(object sender, RoutedEventArgs args)
    {
        if (XamlRoot is null || _shell.Session is null)
        {
            return;
        }

        // Route through the shell so its single re-entrancy guard covers both
        // F11 and this button; FeaturesChanged reloads the Audit Log/settings.
        _shell.RequestFeatures();
    }

    private void OnCostCentresClick(object sender, RoutedEventArgs args) =>
        _shell.RequestNavigation("CostCentres");

    private async void OnAddGeneralNoteClick(object sender, RoutedEventArgs args)
    {
        await _viewModel.AddGeneralNoteAsync();
        ShowStatus();
    }

    private async void OnLoadMoreAuditClick(object sender, RoutedEventArgs args)
    {
        await _viewModel.LoadMoreAuditAsync();
        ShowStatus();
    }

    private async void OnOpenAuditLogNote(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is AuditNoteLogRow row && XamlRoot is not null)
        {
            await AuditNoteDetailDialog.ShowAsync(
                XamlRoot,
                row.Note,
                string.IsNullOrWhiteSpace(row.AccountLabel) ? null : row.AccountLabel,
                row.HasVoucher ? row.VoucherLabel : null);
        }
    }

    private void OnOpenNoteVoucher(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is AuditNoteLogRow row &&
            row.Note.VoucherId is Guid voucherId)
        {
            _shell.RequestVoucher(voucherId);
        }
    }

    private async Task LoadAsync()
    {
        await _viewModel.LoadAsync();

        BookSettingsContent.Visibility = _viewModel.IsBookOpen
            ? Visibility.Visible
            : Visibility.Collapsed;
        EmptyState.Visibility = _viewModel.IsBookOpen
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (!_viewModel.IsBookOpen)
        {
            Status.IsOpen = false;
            return;
        }

        BookPathText.Text = _viewModel.BookPath;
        BookNameBox.Text = _viewModel.BookName;
        LegalNameBox.Text = _viewModel.LegalName;
        CurrencyBox.Text = _viewModel.Currency;
        DecimalPlacesBox.Text = _viewModel.DecimalPlaces;
        FiscalYearStartBox.Text = _viewModel.FiscalYearStartMonth;
        BooksStartDateBox.Text = _viewModel.BooksStartDate;
        SecuritySummaryText.Text = _viewModel.SecuritySummary;
        ProtectBookButton.Visibility = _viewModel.IsEncrypted ? Visibility.Collapsed : Visibility.Visible;

        LockHint.Text = _viewModel.LockExplanation;
        CurrencyBox.IsReadOnly = _viewModel.IsCoreLocked;
        DecimalPlacesBox.IsReadOnly = _viewModel.IsCoreLocked;
        FiscalYearStartBox.IsReadOnly = _viewModel.IsCoreLocked;
        BooksStartDateBox.IsReadOnly = _viewModel.IsCoreLocked;
        SaveCoreButton.IsEnabled = _viewModel.CanSaveCore;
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

    private async void OnProtectBookClick(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.IsBookOpen || XamlRoot is null)
        {
            return;
        }

        var dialog = new BookSecurityDialog { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || !dialog.IsValidated)
        {
            return;
        }

        await _viewModel.ProtectBookAsync(dialog.Username, dialog.Password);
        await LoadAsync();
        ShowStatus();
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
