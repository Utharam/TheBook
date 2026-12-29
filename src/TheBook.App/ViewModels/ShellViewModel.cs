using CommunityToolkit.Mvvm.ComponentModel;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.Exceptions;
using TheBook.Data.ImportExport.Tally;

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
    private bool _offerSecuritySetup;
    private string? _lastUnlockedPath;
    private string? _lastUnlockedUsername;
    private string? _lastUnlockedPassword;

    public ShellViewModel(CompanyLibraryService library)
    {
        ArgumentNullException.ThrowIfNull(library);
        _library = library;
    }

    /// <summary>Raised after a book was created or opened, on the UI thread.</summary>
    public event Action? BookOpened;

    /// <summary>
    /// Raised by any "Set opening balance" entry point. The shell owns navigation,
    /// so every entry point ends up in the same batch editor.
    /// </summary>
    public event Action<Guid?>? OpeningBalancesRequested;

    /// <summary>
    /// Raised by any "New entry" entry point; the shell routes it to the entry
    /// page with the requested type. A null request means a default Journal.
    /// </summary>
    public event Action<ManualEntryRequest?>? ManualJournalRequested;

    /// <summary>
    /// Raised by pages that need to change the shell destination by tag. The
    /// shell owns navigation, so rail selection and the content frame agree.
    /// </summary>
    public event Action<string>? NavigationRequested;

    /// <summary>Raised when a page wants one voucher's detail page.</summary>
    public event Action<Guid>? VoucherRequested;

    /// <summary>Raised by the Familiar Gateway home to open the Go To palette.</summary>
    public event Action? CommandPaletteRequested;

    /// <summary>Raised by the Familiar Gateway home to open the shortcut sheet.</summary>
    public event Action? ShortcutSheetRequested;

    /// <summary>Raised when a page asks the shell to show its exit prompt (Gateway Esc/Q at root).</summary>
    public event Action? ExitRequested;

    /// <summary>Raised when a page asks for the Daybook, optionally filtered to one voucher type.</summary>
    public event Action<VoucherType?>? DaybookRequested;

    /// <summary>Raised when a page asks for one account's ledger statement.</summary>
    public event Action<Guid>? LedgerRequested;

    /// <summary>Raised to record a general audit note over the current page.</summary>
    public event Action? AuditNoteRequested;

    /// <summary>Raised to open Book Settings at the Audit Log section.</summary>
    public event Action? AuditLogRequested;

    /// <summary>Raised to open the F11 Features dialog for the open book.</summary>
    public event Action? FeaturesRequested;

    /// <summary>Raised after the open book's feature flags change in the shell.</summary>
    public event Action? FeaturesChanged;

    public void RequestAuditNote() => AuditNoteRequested?.Invoke();

    public void RequestAuditLog() => AuditLogRequested?.Invoke();

    public void RequestFeatures() => FeaturesRequested?.Invoke();

    /// <summary>
    /// The open book's effective F11 features. Defaults apply until a book is
    /// opened and refreshed; flags are hide-only and never alter ledger data.
    /// </summary>
    [ObservableProperty]
    public partial BookFeatures Features { get; set; } = BookFeatures.Default;

    public bool SalesPurchaseEnabled => Features.SalesPurchaseEnabled;

    public bool FxEnabled => Features.FxEnabled;

    public bool CostCentresEnabled => Features.CostCentresEnabled;

    public bool BillByBillEnabled => Features.BillByBillEnabled;

    partial void OnFeaturesChanged(BookFeatures value)
    {
        OnPropertyChanged(nameof(SalesPurchaseEnabled));
        OnPropertyChanged(nameof(FxEnabled));
        OnPropertyChanged(nameof(CostCentresEnabled));
        OnPropertyChanged(nameof(BillByBillEnabled));
        FeaturesChanged?.Invoke();
    }

    /// <summary>Replaces the live feature flags (for example after the F11 dialog saves).</summary>
    public void ApplyFeatures(BookFeatures features)
    {
        ArgumentNullException.ThrowIfNull(features);
        Features = features;
    }

    /// <summary>Reloads the open book's feature flags from its book_features table.</summary>
    public async Task RefreshFeaturesAsync()
    {
        if (_session is null)
        {
            Features = BookFeatures.Default;
            return;
        }

        Features = await new BookFeaturesRepository(_session).GetAsync();
    }

    public void RequestCommandPalette() => CommandPaletteRequested?.Invoke();

    public void RequestShortcutSheet() => ShortcutSheetRequested?.Invoke();

    /// <summary>Asks the shell to show the exit prompt.</summary>
    public void RequestExit() => ExitRequested?.Invoke();

    /// <summary>Asks the shell to open the Daybook, optionally filtered to one voucher type.</summary>
    public void RequestDaybook(VoucherType? type = null) => DaybookRequested?.Invoke(type);

    /// <summary>Asks the shell to open one account's ledger statement.</summary>
    public void RequestLedger(Guid accountId)
    {
        if (accountId != Guid.Empty)
        {
            LedgerRequested?.Invoke(accountId);
        }
    }

    [ObservableProperty]
    public partial string BookName { get; set; } = "No book open";

    /// <summary>True only until the first-run opening-balance prompt is offered.</summary>
    public bool IsNewlyCreated { get; private set; }

    public bool HasBook => _session is not null;

    public BookSession? Session => _session;

    /// <summary>
    /// True once after a new book is created or imported, so the shell can offer
    /// the optional security setup prompt.
    /// </summary>
    public bool TakeOfferSecuritySetup()
    {
        var offer = _offerSecuritySetup;
        _offerSecuritySetup = false;
        return offer;
    }

    /// <summary>In-memory credentials for the open protected book; never persisted.</summary>
    internal string? ActiveSecurityUsername =>
        _session?.IsEncrypted == true ? _session.ProfileName : null;

    internal string? ActiveSecurityPassword =>
        _session?.IsEncrypted == true ? _lastUnlockedPassword : null;

    public void RequestOpeningBalances(Guid? focusAccountId = null) =>
        OpeningBalancesRequested?.Invoke(focusAccountId);

    public void RequestManualJournal() =>
        RequestManualJournal(null);

    public void RequestManualJournal(ManualEntryRequest? request) =>
        ManualJournalRequested?.Invoke(request);

    /// <summary>Asks the shell to navigate to a rail destination by tag.</summary>
    public void RequestNavigation(string tag)
    {
        if (!string.IsNullOrWhiteSpace(tag))
        {
            NavigationRequested?.Invoke(tag);
        }
    }

    /// <summary>Asks the shell to open one voucher's detail page.</summary>
    public void RequestVoucher(Guid voucherId)
    {
        if (voucherId != Guid.Empty)
        {
            VoucherRequested?.Invoke(voucherId);
        }
    }

    public void ClearNewlyCreated() => IsNewlyCreated = false;

    public async Task CreateBookAsync(string path, BookSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);

        var session = await _library.CreateAsync(path, settings);
        IsNewlyCreated = true;
        _offerSecuritySetup = true;
        ClearUnlockedCredentials();
        await SwapSessionAsync(session);
    }

    public async Task ImportTallyBookAsync(string path, BookSettings settings, TallyImportPlan plan)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(plan);

        var session = await _library.CreateFromTallyAsync(path, settings, plan);

        // The imported book already has Tally's chart and opening balances, so
        // skip the starter-chart opening-balances prompt that follows CreateAsync.
        IsNewlyCreated = false;
        _offerSecuritySetup = true;
        ClearUnlockedCredentials();
        await SwapSessionAsync(session);
    }

    /// <summary>Streams a Tally XML import into a new book and opens it.</summary>
    public async Task ImportTallyBookAsync(
        string path,
        BookSettings settings,
        TallyMasterExport masters,
        string transactionsPath,
        TallyImportOptions options,
        IProgress<TallyImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);
        ArgumentNullException.ThrowIfNull(options);

        var session = await _library.CreateFromTallyAsync(
            path, settings, masters, transactionsPath, options, progress, cancellationToken);
        IsNewlyCreated = false;
        _offerSecuritySetup = true;
        ClearUnlockedCredentials();
        await SwapSessionAsync(session);
    }

    public async Task OpenBookAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        if (_session is not null &&
            string.Equals(Path.GetFullPath(_session.Path), fullPath, StringComparison.OrdinalIgnoreCase))
        {
            IsNewlyCreated = false;
            BookOpened?.Invoke();
            return;
        }

        BookSession session;
        if (BookSecurityStore.IsProtected(fullPath))
        {
            if (string.Equals(_lastUnlockedPath, fullPath, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(_lastUnlockedUsername) &&
                _lastUnlockedPassword is not null)
            {
                session = await _library.OpenEncryptedAsync(
                    fullPath, _lastUnlockedUsername, _lastUnlockedPassword);
            }
            else
            {
                throw new BookPasswordRequiredException(
                    "This book is protected. Enter a profile name and password to open it.");
            }
        }
        else
        {
            session = await _library.OpenAsync(path);
            ClearUnlockedCredentials();
        }

        IsNewlyCreated = false;
        await SwapSessionAsync(session);
    }

    /// <summary>Opens a protected book with credentials collected by the login dialog.</summary>
    public async Task OpenEncryptedBookAsync(string path, string username, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var session = await _library.OpenEncryptedAsync(fullPath, username, password);
        RememberUnlockedCredentials(fullPath, username, password);
        IsNewlyCreated = false;
        await SwapSessionAsync(session);
    }

    /// <summary>Encrypts the open in-memory-unencrypted book and remembers its profile.</summary>
    public async Task ProtectOpenBookAsync(string username, string password)
    {
        var session = _session ?? throw new InvalidOperationException("Open a book first.");
        await session.EnableEncryptionAsync(username, password);
        RememberUnlockedCredentials(session.Path, username, password);
    }

    private void RememberUnlockedCredentials(string path, string username, string password)
    {
        _lastUnlockedPath = Path.GetFullPath(path);
        _lastUnlockedUsername = username.Trim();
        _lastUnlockedPassword = password;
    }

    private void ClearUnlockedCredentials()
    {
        _lastUnlockedPath = null;
        _lastUnlockedUsername = null;
        _lastUnlockedPassword = null;
    }

    /// <summary>Closes the open session, if any.</summary>
    public async Task ShutdownAsync()
    {
        BookOpened = null;
        OpeningBalancesRequested = null;
        ManualJournalRequested = null;
        NavigationRequested = null;
        VoucherRequested = null;
        CommandPaletteRequested = null;
        ShortcutSheetRequested = null;
        ExitRequested = null;
        DaybookRequested = null;
        LedgerRequested = null;
        AuditNoteRequested = null;
        AuditLogRequested = null;
        FeaturesRequested = null;
        FeaturesChanged = null;
        Features = BookFeatures.Default;
        IsNewlyCreated = false;
        _offerSecuritySetup = false;
        ClearUnlockedCredentials();
        if (_session is not null)
        {
            var session = _session;
            _session = null;
            await session.DisposeAsync();
        }
    }

    /// <summary>
    /// Closes the open book without leaving the app: the session is disposed
    /// and the .lock released, but the shell stays alive for reopening.
    /// </summary>
    public async Task CloseBookAsync()
    {
        if (_session is null)
        {
            return;
        }

        var session = _session;
        _session = null;
        BookName = "No book open";
        Features = BookFeatures.Default;
        OnPropertyChanged(nameof(HasBook));
        await session.DisposeAsync();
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
        Features = BookFeatures.Default;
        OnPropertyChanged(nameof(HasBook));
        try
        {
            Features = await new BookFeaturesRepository(session).GetAsync();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // Features stay at safe defaults; the page can refresh again on open.
        }

        BookOpened?.Invoke();
    }
}
