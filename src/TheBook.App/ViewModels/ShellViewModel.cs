using CommunityToolkit.Mvvm.ComponentModel;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>
/// Shell state: which book is open and what the header should show.
/// <see cref="BookSession"/> remains the only owner of the open book;
/// the shell holds the session reference for the lifetime of the window.
/// </summary>
public partial class ShellViewModel : ObservableObject
{
    private readonly CompanyLibraryService _library;
    private BookSession? _session;

    public ShellViewModel(CompanyLibraryService library)
    {
        ArgumentNullException.ThrowIfNull(library);
        _library = library;
    }

    /// <summary>Raised after a book was created or opened, on the UI thread.</summary>
    public event Action? BookOpened;

    [ObservableProperty]
    public partial string BookName { get; set; } = "No book open";

    public bool HasBook => _session is not null;

    public BookSession? Session => _session;

    public async Task CreateBookAsync(string path, BookSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);

        var session = await _library.CreateAsync(path, settings);
        await SwapSessionAsync(session);
    }

    public async Task OpenBookAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        if (_session is not null &&
            string.Equals(Path.GetFullPath(_session.Path), fullPath, StringComparison.OrdinalIgnoreCase))
        {
            BookOpened?.Invoke();
            return;
        }

        var session = await _library.OpenAsync(path);
        await SwapSessionAsync(session);
    }

    /// <summary>Closes the open session, if any.</summary>
    public async Task ShutdownAsync()
    {
        BookOpened = null;
        if (_session is not null)
        {
            var session = _session;
            _session = null;
            await session.DisposeAsync();
        }
    }

    private async Task SwapSessionAsync(BookSession session)
    {
        var previous = _session;
        _session = session;
        if (previous is not null)
        {
            await previous.DisposeAsync();
        }

        BookName = session.Settings.Name;
        OnPropertyChanged(nameof(HasBook));
        BookOpened?.Invoke();
    }
}
