using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Data;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>
/// The app Settings page: per-user appearance (theme and layout) and a link to
/// the open book's settings. Theme and layout live in
/// %LOCALAPPDATA%\TheBook\settings.json; book-scoped options live on
/// <see cref="BookSettingsViewModel"/> and in the .ledger file.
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
    public partial AppTheme SelectedTheme { get; set; } = AppTheme.System;

    [ObservableProperty]
    public partial AppLayout SelectedLayout { get; set; } = AppLayout.Utharam;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    public async Task LoadAsync()
    {
        IsBookOpen = _shell.Session is not null;

        var appSettings = await _settingsStore.LoadAsync();
        SelectedTheme = ThemeService.FromName(appSettings.Theme);
        SelectedLayout = LayoutService.FromName(appSettings.Layout);
    }

    /// <summary>Asks the shell to open the Book settings page for the open book.</summary>
    public void OpenBookSettings() => _shell.RequestNavigation("BookSettings");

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

    // The command palette opens backup and Tally export directly through this
    // view model, so the book actions stay available here as thin delegates.

    public async Task BackupAsync(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var session = RequireSession();
        await BackupService.CreateBackupAsync(session, destinationPath);
        Succeed($"A backup was saved to {destinationPath}");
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

    private void Succeed(string message)
    {
        HasError = false;
        StatusText = message;
    }
}
