using Microsoft.Extensions.DependencyInjection;
using TheBook.Data;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App;

/// <summary>
/// Composes the application's dependency container.
/// </summary>
public static class AppHost
{
    public static IServiceProvider Services { get; private set; } = default!;

    public static void Build()
    {
        if (Services is not null)
        {
            return;
        }

        var services = new ServiceCollection();

        var recentBooksPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TheBook",
            "settings.json");
        var appSettings = new AppSettingsStore(recentBooksPath);
        services.AddSingleton(appSettings);
        services.AddSingleton(new RecentBooksStore(appSettings));
        services.AddSingleton<CompanyLibraryService>();

        var reportPreferencesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TheBook",
            "report-preferences.json");
        services.AddSingleton(new ReportPreferencesStore(reportPreferencesPath));

        var reviewDismissalsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TheBook",
            "review-dismissals.json");
        services.AddSingleton(new ReviewDismissalStore(reviewDismissalsPath));

        services.AddSingleton(new AgentSettingsStore(AgentSettingsStore.DefaultFilePath));
        services.AddSingleton<AgentConsoleService>();

        services.AddSingleton<ThemeService>();
        services.AddSingleton<LayoutService>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<CommandDispatcher>();
        services.AddSingleton<CompanyLibraryViewModel>();
        services.AddSingleton<ChartOfAccountsViewModel>();
        services.AddSingleton<OpeningBalancesViewModel>();

        // Settings is rebuilt per visit so it always reads the open book's
        // current lock state and the saved theme.
        services.AddTransient<SettingsViewModel>();

        // Report screens are reached by navigation and hold no global state;
        // each visit gets a fresh view model seeded from the per-book prefs.
        services.AddTransient<DaybookViewModel>();
        services.AddTransient<LedgerViewModel>();
        services.AddTransient<TrialBalanceViewModel>();
        services.AddTransient<ProfitAndLossViewModel>();
        services.AddTransient<BalanceSheetViewModel>();
        services.AddTransient<ReviewScanViewModel>();

        // The home is rebuilt per visit so it always reflects today and the
        // current fiscal year; it persists no state of its own.
        services.AddTransient<HomeViewModel>();

        // Familiar Gateway and Dashboard are likewise rebuilt per visit: the
        // gateway starts at its root panel and the dashboard re-reads the book.
        services.AddTransient<FamiliarGatewayViewModel>();
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<SelectLedgerViewModel>();

        // The launcher and designer are rebuilt per visit so they always read
        // the current template and account state from the open book.
        services.AddTransient<FlowLauncherViewModel>();
        services.AddTransient<FlowDesignerViewModel>();

        Services = services.BuildServiceProvider();
    }

    /// <summary>
    /// The main window, set at startup so the report file picker can attach to
    /// it (unpackaged FileSavePicker requires the window handle).
    /// </summary>
    public static MainWindow? MainWindow { get; set; }
}
