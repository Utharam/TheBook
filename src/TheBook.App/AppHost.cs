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
            "recent-books.json");
        services.AddSingleton(new RecentBooksStore(recentBooksPath));
        services.AddSingleton<CompanyLibraryService>();

        services.AddSingleton<ThemeService>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<CompanyLibraryViewModel>();
        services.AddSingleton<ChartOfAccountsViewModel>();
        services.AddSingleton<OpeningBalancesViewModel>();

        Services = services.BuildServiceProvider();
    }
}
