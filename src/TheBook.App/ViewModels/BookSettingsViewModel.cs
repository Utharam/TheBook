using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core.Audit;
using TheBook.Data;
using TheBook.Data.Audit;
using TheBook.Data.ImportExport;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>One audit note in the Book Settings audit log (read-only).</summary>
public sealed record AuditNoteLogRow(
    AuditNote Note,
    string Number,
    string DateText,
    string ReasonLabel,
    string Narrative,
    string AccountLabel,
    string VoucherLabel,
    bool HasVoucher)
{
    public override string ToString() => $"{Number} [{ReasonLabel}] {Narrative}";
}

/// <summary>One audit event in the Book Settings event log (read-only).</summary>
public sealed record AuditEventLogRow(
    AuditEvent Event,
    string TimeText,
    string EventType,
    string EntityText,
    string Summary,
    string DetailsText)
{
    public override string ToString() => $"{TimeText} {EventType}: {Summary}";
}

/// <summary>
/// The Book settings page: book identity, the locked core properties, and the
/// portability actions (backup, share a copy, CSV import, JSON export, Tally
/// XML export). Book data lives in the .ledger file; per-user options stay in
/// the app Settings page and %LOCALAPPDATA%\TheBook\settings.json.
/// </summary>
public partial class BookSettingsViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;

    public BookSettingsViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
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
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial bool IsEncrypted { get; set; }

    [ObservableProperty]
    public partial string SecuritySummary { get; set; } =
        "This book is not encrypted. Add a profile password to encrypt the .ledger file on disk.";

    /// <summary>Why the core properties are locked, shown once they are.</summary>
    public string LockExplanation => IsCoreLocked
        ? "The currency, decimal places, fiscal year start, and books start date are locked " +
          "after the first voucher: changing them would put posted amounts outside the " +
          "scale, currency, or fiscal year they were entered under. The name and legal " +
          "name remain editable."
        : "These properties may change only while the book has no vouchers, so every " +
          "posted amount keeps the scale, currency, and fiscal year it was entered under.";

    public bool CanSaveCore => IsBookOpen && !IsCoreLocked;

    // ---- Audit log (read-only; notes/events are append-only) ----

    private IReadOnlyList<AuditNoteLogRow> _allAuditNotes = [];
    private IReadOnlyList<AuditEventLogRow> _allAuditEvents = [];
    private int _auditLimit = 200;

    /// <summary>Raised by the page to record a general audit note.</summary>
    public event Func<Task<AuditNote?>>? AddGeneralNoteRequested;

    public ObservableCollection<AuditNoteLogRow> AuditNotes { get; } = [];

    public ObservableCollection<AuditEventLogRow> AuditEvents { get; } = [];

    public bool HasNoAuditNotes => AuditNotes.Count == 0;

    public bool HasNoAuditEvents => AuditEvents.Count == 0;

    public IReadOnlyList<string> AuditEventTypeOptions { get; } =
    [
        "All",
        AuditEventTypes.VoucherPosted,
        AuditEventTypes.OpeningPosted,
        AuditEventTypes.VoucherReversed,
        AuditEventTypes.FlowPosted,
        AuditEventTypes.AuditNoteAdded,
    ];

    [ObservableProperty]
    public partial string AuditNoteSearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AuditEventSearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedAuditEventType { get; set; } = "All";

    [ObservableProperty]
    public partial AuditEventLogRow? SelectedAuditEventRow { get; set; }

    [ObservableProperty]
    public partial string SelectedAuditEventDetails { get; set; } = string.Empty;

    partial void OnAuditNoteSearchTextChanged(string value) => ApplyAuditFilters();

    partial void OnAuditEventSearchTextChanged(string value) => ApplyAuditFilters();

    partial void OnSelectedAuditEventTypeChanged(string value) => ApplyAuditFilters();

    partial void OnSelectedAuditEventRowChanged(AuditEventLogRow? value) =>
        SelectedAuditEventDetails = value?.DetailsText ?? string.Empty;

    /// <summary>Loads the recent audit notes and events for the open book.</summary>
    public async Task LoadAuditLogAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            _allAuditNotes = [];
            _allAuditEvents = [];
            ApplyAuditFilters();
            return;
        }

        try
        {
            var accountsById = (await new AccountRepository(session).GetAllAsync())
                .ToDictionary(account => account.Id);
            var voucherNumbers = new Dictionary<Guid, string>();
            var noteRows = new List<AuditNoteLogRow>();
            var voucherRepository = new VoucherRepository(session);
            foreach (var note in await new AuditNoteRepository(session).GetRecentAsync(_auditLimit))
            {
                var accountLabel = note.AccountId is Guid accountId &&
                    accountsById.TryGetValue(accountId, out var account)
                    ? account.Name
                    : string.Empty;
                var voucherLabel = string.Empty;
                if (note.VoucherId is Guid voucherId)
                {
                    if (!voucherNumbers.TryGetValue(voucherId, out var number))
                    {
                        number = (await voucherRepository.GetAsync(voucherId))?.Number ?? string.Empty;
                        voucherNumbers[voucherId] = number;
                    }

                    voucherLabel = number;
                }

                noteRows.Add(new AuditNoteLogRow(
                    note,
                    note.Number,
                    note.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    AuditReasonCodes.DisplayLabel(note.Reason),
                    note.Narrative,
                    accountLabel,
                    voucherLabel,
                    note.VoucherId is not null));
            }

            _allAuditNotes = noteRows;
            _allAuditEvents = (await new AuditEventRepository(session).GetRecentAsync(_auditLimit))
                .Select(auditEvent => new AuditEventLogRow(
                    auditEvent,
                    auditEvent.OccurredAt.ToLocalTime().ToString(
                        "dd MMM yyyy HH:mm", CultureInfo.InvariantCulture),
                    auditEvent.EventType,
                    auditEvent.EntityId is null
                        ? auditEvent.EntityType
                        : $"{auditEvent.EntityType} {auditEvent.EntityId}",
                    auditEvent.Summary,
                    PrettyJson(auditEvent.DetailsJson)))
                .ToList();
            ApplyAuditFilters();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            Fail($"The audit log could not be read: {exception.Message}");
        }
    }

    /// <summary>Loads the next page of audit notes and events.</summary>
    public async Task LoadMoreAuditAsync()
    {
        _auditLimit += 200;
        await LoadAuditLogAsync();
    }

    /// <summary>Records a general audit note through the page dialog, then reloads the log.</summary>
    public async Task AddGeneralNoteAsync()
    {
        if (AddGeneralNoteRequested is null)
        {
            return;
        }

        var note = await AddGeneralNoteRequested();
        if (note is not null)
        {
            await LoadAuditLogAsync();
            Succeed($"Audit note {note.Number} added. Notes never affect balances.");
        }
    }

    private void ApplyAuditFilters()
    {
        AuditNotes.Clear();
        foreach (var row in _allAuditNotes)
        {
            if (string.IsNullOrWhiteSpace(AuditNoteSearchText) ||
                row.Number.Contains(AuditNoteSearchText, StringComparison.OrdinalIgnoreCase) ||
                row.Narrative.Contains(AuditNoteSearchText, StringComparison.OrdinalIgnoreCase) ||
                row.ReasonLabel.Contains(AuditNoteSearchText, StringComparison.OrdinalIgnoreCase) ||
                row.AccountLabel.Contains(AuditNoteSearchText, StringComparison.OrdinalIgnoreCase))
            {
                AuditNotes.Add(row);
            }
        }

        AuditEvents.Clear();
        foreach (var row in _allAuditEvents)
        {
            var typeMatches = SelectedAuditEventType == "All" ||
                string.Equals(row.EventType, SelectedAuditEventType, StringComparison.Ordinal);
            var searchMatches = string.IsNullOrWhiteSpace(AuditEventSearchText) ||
                row.EventType.Contains(AuditEventSearchText, StringComparison.OrdinalIgnoreCase) ||
                row.Summary.Contains(AuditEventSearchText, StringComparison.OrdinalIgnoreCase) ||
                row.EntityText.Contains(AuditEventSearchText, StringComparison.OrdinalIgnoreCase);
            if (typeMatches && searchMatches)
            {
                AuditEvents.Add(row);
            }
        }

        if (SelectedAuditEventRow is not null && !AuditEvents.Contains(SelectedAuditEventRow))
        {
            SelectedAuditEventRow = null;
        }

        OnPropertyChanged(nameof(HasNoAuditNotes));
        OnPropertyChanged(nameof(HasNoAuditEvents));
    }

    private static string PrettyJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return string.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return json;
        }
    }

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
            IsEncrypted = false;
            SecuritySummary =
                "This book is not encrypted. Add a profile password to encrypt the .ledger file on disk.";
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
            IsEncrypted = session.IsEncrypted || BookSecurityStore.IsProtected(session.Path);
            SecuritySummary = IsEncrypted
                ? $"This book is encrypted. Active profile: {session.ProfileName ?? "unknown"}. " +
                  "The password and key are not stored in the book; keep the .ledger.auth sidecar with the book."
                : "This book is not encrypted. Add a profile password to encrypt the .ledger file on disk.";
        }

        OnPropertyChanged(nameof(LockExplanation));
        OnPropertyChanged(nameof(CanSaveCore));
        await LoadAuditLogAsync();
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

    public async Task BackupAsync(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var session = RequireSession();
        await BackupService.CreateBackupAsync(session, destinationPath);
        Succeed($"A backup was saved to {destinationPath}");
    }

    /// <summary>Encrypts the open book with a new admin profile.</summary>
    public async Task ProtectBookAsync(string username, string password)
    {
        var session = RequireSession();
        try
        {
            await _shell.ProtectOpenBookAsync(username, password);
            IsEncrypted = true;
            SecuritySummary =
                $"This book is encrypted. Active profile: {session.ProfileName}. " +
                "The password and key are not stored in the book; keep the .ledger.auth sidecar with the book.";
            Succeed(
                "The book is now encrypted. There is no backdoor or recovery key — keep the profile password safe.");
        }
        catch (Exception exception)
        {
            Fail($"The book could not be encrypted: {exception.Message}");
        }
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
