using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>A recent book as shown in the library list.</summary>
public sealed record RecentBookItem(string Path, string Name, DateTimeOffset LastOpened)
{
    public string LastOpenedText => LastOpened.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);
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

    [ObservableProperty]
    public partial bool HasRecent { get; set; }

    [RelayCommand]
    public async Task LoadAsync()
    {
        var books = await _library.GetRecentAsync();
        Recent.Clear();
        foreach (var book in books)
        {
            Recent.Add(new RecentBookItem(book.Path, book.Name, book.LastOpened));
        }

        HasRecent = Recent.Count > 0;
    }

    public async Task CreateBookAsync(BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var path = ComputeBookPath(settings.Name);
        await _shell.CreateBookAsync(path, settings);
    }

    public async Task OpenBookAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await _shell.OpenBookAsync(path);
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
        Directory.CreateDirectory(directory);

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

    public static string FormatLastOpened(DateTimeOffset lastOpened) =>
        new RecentBookItem(string.Empty, string.Empty, lastOpened).LastOpenedText;
}
