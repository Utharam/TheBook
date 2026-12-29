using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport.Tally;

namespace TheBook_App.ViewModels;

/// <summary>A recent book as shown in the library list.</summary>
public sealed record RecentBookItem(string Path, string Name, DateTimeOffset LastOpened, bool IsOpen = false)
{
    public string LastOpenedText => LastOpened.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);

    public override string ToString() =>
        IsOpen ? $"{Name} · currently open" : Name;
}

/// <summary>
/// The company library: recent books with create / open / remove-recent.
/// Removing a recent entry never deletes the book file.
/// </summary>
public partial class CompanyLibraryViewModel : ObservableObject
{
    private readonly CompanyLibraryService _library;
    private readonly ShellViewModel _shell;

    public CompanyLibraryViewModel(CompanyLibraryService library, ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(shell);
        _library = library;
        _shell = shell;
    }

    public ObservableCollection<RecentBookItem> Recent { get; } = [];

    [RelayCommand]
    public async Task LoadAsync()
    {
        var books = await _library.GetRecentAsync();
        var openPath = _shell.Session?.Path;
        Recent.Clear();
        foreach (var book in books)
        {
            var isOpen = openPath is not null &&
                string.Equals(book.Path, openPath, StringComparison.OrdinalIgnoreCase);
            Recent.Add(new RecentBookItem(book.Path, book.Name, book.LastOpened, isOpen));
        }
    }

    public async Task CreateBookAsync(BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var path = ComputeBookPath(settings.Name);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await _shell.CreateBookAsync(path, settings);
    }

    public async Task ImportTallyAsync(TallyImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var options = plan.Options;
        var path = ComputeBookPath(options.BookName);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // The settings mirror the validated plan options so the new book's
        // name, currency, scale, fiscal year, and start date stay identical
        // to the plan the import wrote its amounts and dates against.
        var settings = new BookSettings(
            options.BookName,
            options.Currency,
            options.DecimalPlaces,
            options.FiscalYearStartMonth,
            options.BooksStartDate);

        await _shell.ImportTallyBookAsync(path, settings, plan);
    }

    public async Task ImportTallyAsync(
        TallyMasterExport masters,
        string transactionsPath,
        TallyImportOptions options,
        IProgress<TallyImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);
        ArgumentNullException.ThrowIfNull(options);

        var path = ComputeBookPath(options.BookName);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var settings = new BookSettings(
            options.BookName,
            options.Currency,
            options.DecimalPlaces,
            options.FiscalYearStartMonth,
            options.BooksStartDate);
        await _shell.ImportTallyBookAsync(
            path, settings, masters, transactionsPath, options, progress, cancellationToken);
    }

    public async Task OpenBookAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await _shell.OpenBookAsync(path);
    }

    public async Task OpenEncryptedBookAsync(string path, string username, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await _shell.OpenEncryptedBookAsync(path, username, password);
    }

    public async Task RemoveRecentAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await _library.RemoveRecentAsync(path);
        await LoadAsync();
    }

    /// <summary>
    /// Computes the .ledger file path for a new company under the user's
    /// Documents folder, appending a sequence number when it exists.
    /// </summary>
    public static string ComputeBookPath(string companyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(companyName);

        var safeName = SanitizeFileName(companyName);
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "The Book");

        var candidate = Path.Combine(directory, safeName + ".ledger");
        var index = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(directory, $"{safeName} ({index}).ledger");
            index++;
        }

        return candidate;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            builder.Append(Array.IndexOf(invalid, character) >= 0 ? '_' : character);
        }

        var result = builder.ToString().Trim();
        return result.Length == 0 ? "Company" : result;
    }
}
