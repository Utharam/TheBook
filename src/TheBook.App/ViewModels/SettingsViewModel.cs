using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Contracts;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>
/// The Settings page: book identity, the locked core properties, appearance,
/// and the portability actions (backup, share a copy, CSV import, JSON export,
/// Tally XML export).
/// Book data lives in the .ledger file; theme and other UI state stay in
/// %LOCALAPPDATA%\TheBook\settings.json.
/// </summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly AppSettingsStore _settingsStore;
    private readonly ThemeService _theme;
    private readonly LayoutService _layout;

    public SettingsViewModel(
        ShellViewModel shell,
        AppSettingsStore settingsStore,
        ThemeService theme,
        LayoutService layout)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(layout);
        _shell = shell;
        _settingsStore = settingsStore;
        _theme = theme;
        _layout = layout;
    }

    [ObservableProperty]
    public partial bool IsBookOpen { get; set; }

    [ObservableProperty]
    public partial string BookPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BookName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LegalName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Currency { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DecimalPlaces { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FiscalYearStartMonth { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BooksStartDate { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCoreLocked { get; set; }

    [ObservableProperty]
    public partial AppTheme SelectedTheme { get; set; } = AppTheme.System;

    [ObservableProperty]
    public partial AppLayout SelectedLayout { get; set; } = AppLayout.Utharam;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    /// <summary>Why the core properties are locked, shown once they are.</summary>
    public string LockExplanation => IsCoreLocked
        ? "The currency, decimal places, fiscal year start, and books start date are locked " +
          "after the first voucher: changing them would put posted amounts outside the " +
          "scale, currency, or fiscal year they were entered under. The name and legal " +
          "name remain editable."
        : "These properties may change only while the book has no vouchers, so every " +
          "posted amount keeps the scale, currency, and fiscal year it was entered under.";

    public bool CanSaveCore => IsBookOpen && !IsCoreLocked;

    public async Task LoadAsync()
    {
        var session = _shell.Session;
        IsBookOpen = session is not null;

        if (session is null)
        {
            BookPath = string.Empty;
            BookName = string.Empty;
            LegalName = string.Empty;
            Currency = string.Empty;
            DecimalPlaces = string.Empty;
            FiscalYearStartMonth = string.Empty;
            BooksStartDate = string.Empty;
            IsCoreLocked = false;
        }
        else
        {
            var repository = new BookRepository(session);
            BookPath = session.Path;
            BookName = session.Settings.Name;
            LegalName = await repository.GetLegalNameAsync() ?? string.Empty;
            Currency = session.Settings.Currency;
            DecimalPlaces = session.Settings.DecimalPlaces.ToString(CultureInfo.InvariantCulture);
            FiscalYearStartMonth = session.Settings.FiscalYearStartMonth.ToString(CultureInfo.InvariantCulture);
            BooksStartDate = session.Settings.BooksStartDate.ToString(
                "yyyy-MM-dd", CultureInfo.InvariantCulture);
            IsCoreLocked = await repository.HasAnyVoucherAsync();
        }

        OnPropertyChanged(nameof(LockExplanation));
        OnPropertyChanged(nameof(CanSaveCore));

        var appSettings = await _settingsStore.LoadAsync();
        SelectedTheme = ThemeService.FromName(appSettings.Theme);
        SelectedLayout = LayoutService.FromName(appSettings.Layout);
    }

    [RelayCommand]
    public async Task SaveIdentityAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(BookName))
        {
            Fail("The book name cannot be empty.");
            return;
        }

        try
        {
            await new BookRepository(session).UpdateNameAsync(
                BookName.Trim(),
                string.IsNullOrWhiteSpace(LegalName) ? null : LegalName.Trim());
            await session.RefreshSettingsAsync();
            _shell.BookName = session.Settings.Name;
            Succeed("Book name saved.");
        }
        catch (Exception exception)
        {
            Fail($"The book name could not be saved: {exception.Message}");
        }
    }

    [RelayCommand]
    public async Task SaveCoreAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        if (IsCoreLocked)
        {
            Fail("The core book properties are locked after the first voucher.");
            return;
        }

        if (!int.TryParse(
                DecimalPlaces,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var decimalPlaces) ||
            decimalPlaces is < 0 or > 4)
        {
            Fail("Decimal places must be a number from 0 to 4.");
            return;
        }

        if (!int.TryParse(
                FiscalYearStartMonth,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var fiscalYearStartMonth) ||
            fiscalYearStartMonth is < 1 or > 12)
        {
            Fail("The fiscal year start month must be a number from 1 to 12.");
            return;
        }

        if (!DateOnly.TryParseExact(
                BooksStartDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var booksStartDate))
        {
            Fail("The books start date must use the yyyy-MM-dd format.");
            return;
        }

        var currency = Currency.Trim();
        if (currency.Length == 0)
        {
            Fail("The currency cannot be empty.");
            return;
        }

        try
        {
            await new BookRepository(session).UpdateCoreAsync(
                session.Settings with
                {
                    Currency = currency,
                    DecimalPlaces = decimalPlaces,
                    FiscalYearStartMonth = fiscalYearStartMonth,
                    BooksStartDate = booksStartDate,
                });
            await session.RefreshSettingsAsync();
            Currency = session.Settings.Currency;
            Succeed("Book properties saved.");
        }
        catch (Exception exception)
        {
            Fail($"The book properties could not be saved: {exception.Message}");
        }
    }

    [RelayCommand]
    public async Task SetThemeAsync(AppTheme theme)
    {
        _theme.Apply(theme);
        SelectedTheme = theme;
        await _settingsStore.MutateAsync(
            current => current with { Theme = ThemeService.ToName(theme) });
    }

    [RelayCommand]
    public async Task SetLayoutAsync(AppLayout layout)
    {
        SelectedLayout = layout;
        await _layout.ApplyAsync(layout);
    }

    public async Task BackupAsync(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var session = RequireSession();
        await BackupService.CreateBackupAsync(session, destinationPath);
        Succeed($"A backup was saved to {destinationPath}");
    }

    /// <summary>
    /// Shares the book by copying it: closes the session (releasing the .lock),
    /// copies, and reopens the source. The service itself only copies; there is
    /// no merge and no sync.
    /// </summary>
    public async Task<bool> ShareAsync(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var session = _shell.Session;
        if (session is null)
        {
            return false;
        }

        var source = session.Path;
        await _shell.CloseBookAsync();
        var copied = false;
        try
        {
            await ShareService.CopyAsync(source, destinationPath);
            copied = true;
        }
        catch (Exception exception)
        {
            HasError = true;
            StatusText = $"The copy failed: {exception.Message}";
        }
        finally
        {
            await _shell.OpenBookAsync(source);
            await LoadAsync();
        }

        if (copied)
        {
            Succeed($"A copy of the book was saved to {destinationPath}");
        }

        return copied;
    }

    public async Task<CsvImportResult> ImportChartOfAccountsAsync(Stream csv)
    {
        var session = RequireSession();
        var result = await CsvImporter.ImportChartOfAccountsAsync(session, csv);
        Report(result);
        return result;
    }

    public async Task<CsvImportResult> ImportOpeningBalancesAsync(Stream csv)
    {
        var session = RequireSession();
        var result = await CsvImporter.ImportOpeningBalancesAsync(session, csv);
        Report(result);
        return result;
    }

    public async Task ExportJsonAsync(Stream output)
    {
        var session = RequireSession();
        await JsonExporter.ExportBookAsync(session, output);
        Succeed("The book was exported as JSON.");
    }

    public async Task<TallyExportPlan> BuildTallyExportPlanAsync()
    {
        var session = RequireSession();
        return await TallyExportPlanner.BuildAsync(session);
    }

    public async Task ExportTallyAsync(TallyExportPlan plan, string folder)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        await TallyExportXmlWriter.WriteAsync(plan, folder);
        Succeed(
            $"Exported Tally XML to {folder}. In TallyPrime, use Alt+O > Masters for Masters.xml, " +
            "then Alt+O > Transactions for Transactions.xml.");
    }

    private BookSession RequireSession() =>
        _shell.Session ?? throw new InvalidOperationException("Open a book first.");

    private void Report(CsvImportResult result)
    {
        if (result.Success)
        {
            Succeed($"{result.Imported} row(s) imported.");
            return;
        }

        HasError = true;
        StatusText = $"The import failed: {string.Join(' ', result.Errors)}";
    }

    private void Succeed(string message)
    {
        HasError = false;
        StatusText = message;
    }

    private void Fail(string message)
    {
        HasError = true;
        StatusText = message;
    }
}
