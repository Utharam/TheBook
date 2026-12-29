using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Contracts;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Data;
using TheBook.Data.Audit;
using TheBook.Reports;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>
/// A request to open the Daybook with one voucher type preselected (the Familiar
/// Gateway registers). The filter applies to this visit only; the saved
/// per-book preference is left untouched until the user changes a filter.
/// </summary>
public sealed record DaybookNavigationRequest(VoucherType? Type);

/// <summary>A day header: the date plus the day's debit/credit totals.</summary>
public sealed record DaybookHeaderRow(string DateText, string TotalDebitText, string TotalCreditText)
{
    public override string ToString() => $"{DateText} · total {TotalDebitText} Dr";
}

/// <summary>One voucher with its positive debit/credit totals and a link to the detail page.</summary>
public sealed record DaybookVoucherRow(
    Guid VoucherId,
    string Number,
    string TypeText,
    string NarrationText,
    string ReferenceText,
    string DebitText,
    string CreditText,
    bool HasLines,
    bool IsExpanded)
{
    public override string ToString() => string.IsNullOrWhiteSpace(NarrationText)
        ? $"{Number} · {TypeText}"
        : $"{Number} · {TypeText} · {NarrationText}";
}

/// <summary>One audit note merged into the daybook (read-only; never affects balances).</summary>
public sealed record DaybookAuditNoteRow(
    AuditNote Note,
    string Number,
    string TypeText,
    string NarrationText,
    string ReferenceText,
    string DebitText,
    string CreditText)
{
    public override string ToString() => $"{Number} · Note · {NarrationText}";
}

/// <summary>One expanded voucher line with natural Dr/Cr amounts.</summary>
public sealed record DaybookLineRow(string AccountLabel, string MemoText, string DebitText, string CreditText)
{
    public override string ToString() => string.IsNullOrWhiteSpace(MemoText)
        ? AccountLabel
        : $"{AccountLabel} · {MemoText}";
}

/// <summary>
/// The daybook: a date window, a voucher-type filter, a case-insensitive search
/// over number/narration/reference, rows grouped by date, and expandable
/// voucher lines with click-through to the voucher detail page.
/// </summary>
public partial class DaybookViewModel : ReportViewModelBase
{
    private IReadOnlyList<DaybookEntry> _entries = [];
    private IReadOnlyList<AuditNote> _notes = [];
    private bool _loadingCurrencyFilters;

    /// <summary>Raised by the page to record an audit note; voucher id and date are the prefill.</summary>
    public event Func<Guid?, DateOnly, Task<AuditNote?>>? AddNoteRequested;
    private Dictionary<Guid, Account> _accountsById = new();
    private readonly HashSet<Guid> _expanded = new();

    public DaybookViewModel(ShellViewModel shell, ReportPreferencesStore preferences)
        : base(shell, preferences)
    {
    }

    /// <summary>Raised so the page navigates to the voucher detail page with the daybook list context.</summary>
    public event Action<VoucherNavigationRequest>? VoucherRequested;

    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>Filter index: 0 is all types, then the VoucherType values in enum order.</summary>
    [ObservableProperty]
    public partial int TypeIndex { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    public ObservableCollection<CurrencyFilterOption> CurrencyFilters { get; } = [];

    [ObservableProperty]
    public partial CurrencyFilterOption? SelectedCurrencyFilter { get; set; }

    partial void OnSelectedCurrencyFilterChanged(CurrencyFilterOption? value)
    {
        if (!_loadingCurrencyFilters)
        {
            RequestFilterReload();
        }
    }

    [ObservableProperty]
    public partial bool HasNoVouchers { get; set; }

    [ObservableProperty]
    public partial string EmptyStateText { get; set; } = string.Empty;

    /// <summary>Raised after the row projection changes (load, filter, or expansion).</summary>
    public event Action? RowsReloaded;

    [RelayCommand]
    private void ShowAllTime() => PresetIndex = (int)DatePreset.AllTime;

    [RelayCommand]
    private void ShowThisFiscalYear() => PresetIndex = (int)DatePreset.ThisFiscalYear;

    // "Notes" is appended at index 8 so the saved DaybookType values 0..7 and
    // DaybookNavigationRequest mappings stay valid.
    public IReadOnlyList<string> TypeLabels { get; } =
    [
        "All types", "Opening", "Journal", "Receipt", "Payment", "Contra", "Sales", "Purchase", "Notes",
    ];

    public const int NotesTypeIndex = 8;

    public bool IsNotesOnly => TypeIndex == NotesTypeIndex;

    /// <summary>Records an audit note through the page dialog, then reloads.</summary>
    public async Task<AuditNote?> AddAuditNoteAsync(Guid? voucherId, DateOnly date)
    {
        if (AddNoteRequested is null || _shell.Session is null)
        {
            return null;
        }

        var note = await AddNoteRequested(voucherId, date);
        if (note is not null)
        {
            await ReloadAsync();
            StatusText = $"Audit note {note.Number} added. Notes never affect balances.";
        }

        return note;
    }

    protected override int SectionPreset(ReportPreferences preferences) => preferences.DaybookPreset;

    protected override DateOnly? SectionCustomStart(ReportPreferences preferences) => preferences.DaybookCustomStart;

    protected override DateOnly? SectionCustomEnd(ReportPreferences preferences) => preferences.DaybookCustomEnd;

    /// <summary>The date window, type filter, or search changed; reload and remember.</summary>
    protected override void OnFilterChanged() => _ = ApplyFiltersAsync();

    partial void OnTypeIndexChanged(int value) => RequestFilterReload();

    partial void OnSearchTextChanged(string value) => RequestFilterReload();

    /// <summary>Loads saved preferences and the entries for their window.</summary>
    public async Task LoadAsync(DaybookNavigationRequest? request = null)
    {
        if (_shell.Session is null)
        {
            ErrorText = "Open a book to see its daybook.";
            Rows.Clear();
            return;
        }

        var preferences = await LoadPreferencesAsync();
        await LoadCurrencyFiltersAsync();
        _suppressPreferenceWrites = true;
        try
        {
            // A Gateway register request overrides the saved type for this
            // visit only (index 0 is All types; types follow in enum order).
            TypeIndex = request?.Type is { } type
                ? (int)type + 1
                : preferences.DaybookType;
        }
        finally
        {
            _suppressPreferenceWrites = false;
        }

        await ReloadAsync();
        MarkReady();
    }

    private async Task LoadCurrencyFiltersAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        _loadingCurrencyFilters = true;
        try
        {
            var selectedCode = SelectedCurrencyFilter?.Code;
            var currencies = await new CurrencyRepository(session).GetCurrenciesAsync(includeDisabled: true);
            CurrencyFilters.Clear();
            CurrencyFilters.Add(new CurrencyFilterOption("All currencies", null));
            foreach (var currency in currencies)
            {
                CurrencyFilters.Add(new CurrencyFilterOption($"{currency.Code} · {currency.Name}", currency.Code));
            }

            SelectedCurrencyFilter = CurrencyFilters.FirstOrDefault(option =>
                    string.Equals(option.Code, selectedCode, StringComparison.OrdinalIgnoreCase))
                ?? CurrencyFilters[0];
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            CurrencyFilters.Clear();
            CurrencyFilters.Add(new CurrencyFilterOption("All currencies", null));
            SelectedCurrencyFilter = CurrencyFilters[0];
        }
        finally
        {
            _loadingCurrencyFilters = false;
        }
    }

    /// <summary>Applies the current filter state and remembers it for the book.</summary>
    public async Task ApplyFiltersAsync()
    {
        if (_shell.Session is null || !Ready)
        {
            return;
        }
        if (!_suppressPreferenceWrites)
        {
            var custom = (DatePreset)PresetIndex == DatePreset.Custom;
            await _preferences.UpdateAsync(
                _shell.Session!.Path,
                preferences => preferences with
                {
                    DaybookPreset = PresetIndex,
                    DaybookCustomStart = custom ? StartDate : null,
                    DaybookCustomEnd = custom ? EndDate : null,
                    DaybookType = TypeIndex,
                });
        }

        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        var generation = BeginReload();
        var session = _shell.Session!;
        ErrorText = string.Empty;

        var (start, end) = ResolveWindow();
        // Index 0 is the "All types" entry; the remaining indexes map to the
        // VoucherType values in enum order, with "Notes" appended at index 8.
        var notesOnly = IsNotesOnly;
        var currencyCode = SelectedCurrencyFilter?.Code;
        var includeNotes = currencyCode is null && (TypeIndex == 0 || notesOnly);
        VoucherType? type = TypeIndex <= 0 || notesOnly ? null : (VoucherType)(TypeIndex - 1);

        IReadOnlyList<DaybookEntry> entries;
        IReadOnlyList<AuditNote> notes;
        Dictionary<Guid, Account> accountsById;
        try
        {
            entries = notesOnly
                ? []
                : await new DaybookService().GetAsync(
                    session, start, end, type, SearchText, currencyCode: currencyCode);
            notes = includeNotes
                ? (await new AuditNoteRepository(session).GetAllAsync())
                    .Where(note => note.Date >= start && note.Date <= end &&
                        MatchesSearch(note))
                    .OrderBy(note => note.Date)
                    .ThenBy(note => note.CreatedAt)
                    .ToList()
                : [];
            accountsById = (await new AccountRepository(session).GetAllAsync())
                .ToDictionary(account => account.Id);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (IsLatestReload(generation))
            {
                ErrorText = "The daybook could not be read: " + exception.Message;
            }

            return;
        }

        if (!IsLatestReload(generation))
        {
            return;
        }

        _entries = entries;
        _notes = notes;
        _accountsById = accountsById;
        RebuildRows();
        if (notesOnly)
        {
            StatusText = _notes.Count == 0
                ? $"No audit notes {DatePresets.FormatWindow(start, end)}."
                : $"{_notes.Count} audit note{(_notes.Count == 1 ? string.Empty : "s")} · " +
                  DatePresets.FormatWindow(start, end) + ".";
            HasNoVouchers = _notes.Count == 0;
            EmptyStateText = _notes.Count == 0
                ? $"No audit notes in this period. Add one with + Note (Alt+N)."
                : string.Empty;
            return;
        }

        StatusText = _entries.Count == 0
            ? _notes.Count == 0
                ? $"No vouchers {DatePresets.FormatWindow(start, end)}."
                : $"{_notes.Count} audit note{(_notes.Count == 1 ? string.Empty : "s")} · " +
                  DatePresets.FormatWindow(start, end) + "."
            : $"{_entries.Count} voucher{(_entries.Count == 1 ? string.Empty : "s")} · " +
              DatePresets.FormatWindow(start, end) +
              (type is null ? string.Empty : $" of type {type}") +
              (currencyCode is null ? string.Empty : $" in {currencyCode}") +
              (_notes.Count == 0
                  ? string.Empty
                  : $" · {_notes.Count} audit note{(_notes.Count == 1 ? string.Empty : "s")}");
        HasNoVouchers = _entries.Count == 0 && _notes.Count == 0;
        EmptyStateText = HasNoVouchers
            ? $"No vouchers {DatePresets.FormatWindow(start, end)}" +
              (type is null ? string.Empty : $" of type {type}") +
              (string.IsNullOrWhiteSpace(SearchText) ? "." : $" matching “{SearchText.Trim()}”.") +
              " Try another window or show all time."
            : string.Empty;
    }

    private bool MatchesSearch(AuditNote note)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var query = SearchText.Trim();
        return note.Number.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            note.Narrative.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            AuditReasonCodes.DisplayLabel(note.Reason)
                .Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void RebuildRows()
    {
        var settings = _shell.Session!.Settings;
        Rows.Clear();

        var entriesByDay = _entries.GroupBy(entry => entry.Date)
            .ToDictionary(group => group.Key, group => group.ToList());
        var notesByDay = _notes.GroupBy(note => note.Date)
            .ToDictionary(group => group.Key, group => group.ToList());
        var days = entriesByDay.Keys.Concat(notesByDay.Keys)
            .Distinct()
            .OrderByDescending(date => date)
            .ToList();

        foreach (var date in days)
        {
            var day = entriesByDay.GetValueOrDefault(date) ?? [];
            long dayDebit = 0;
            long dayCredit = 0;
            foreach (var entry in day)
            {
                dayDebit += entry.DebitMinor;
                dayCredit += entry.CreditMinor;
            }

            Rows.Add(new DaybookHeaderRow(
                date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                ReportFormatting.Amount(dayDebit, settings),
                ReportFormatting.Amount(dayCredit, settings)));

            foreach (var entry in day)
            {
                Rows.Add(new DaybookVoucherRow(
                    entry.VoucherId,
                    entry.Number,
                    entry.Type.ToString(),
                    VoucherNarration.For(entry, _accountsById),
                    entry.Reference ?? string.Empty,
                    ReportFormatting.Amount(entry.DebitMinor, settings),
                    ReportFormatting.Amount(entry.CreditMinor, settings),
                    entry.Lines.Count > 0,
                    _expanded.Contains(entry.VoucherId)));

                if (!_expanded.Contains(entry.VoucherId))
                {
                    continue;
                }

                foreach (var line in entry.Lines)
                {
                    var label = _accountsById.TryGetValue(line.AccountId, out var account)
                        ? account.Name
                        : "(unknown account)";
                    Rows.Add(new DaybookLineRow(
                        label,
                        line.Memo ?? string.Empty,
                        line.AmountMinor < 0 ? ReportFormatting.Amount(-line.AmountMinor, settings) : string.Empty,
                        line.AmountMinor > 0 ? ReportFormatting.Amount(line.AmountMinor, settings) : string.Empty));
                }
            }

            foreach (var note in notesByDay.GetValueOrDefault(date) ?? [])
            {
                Rows.Add(new DaybookAuditNoteRow(
                    note,
                    note.Number,
                    "Note",
                    $"[{AuditReasonCodes.DisplayLabel(note.Reason)}] {note.Narrative}",
                    AuditReasonCodes.DisplayLabel(note.Reason),
                    "\u2014",
                    "\u2014"));
            }
        }

        RowsReloaded?.Invoke();
    }

    public void ToggleLines(DaybookVoucherRow row)
    {
        if (!row.HasLines)
        {
            return;
        }

        if (!_expanded.Remove(row.VoucherId))
        {
            _ = _expanded.Add(row.VoucherId);
        }

        RebuildRows();
    }

    /// <summary>The date of a loaded voucher, for audit-note prefill.</summary>
    public DateOnly? DateForVoucher(Guid voucherId) =>
        _entries.FirstOrDefault(entry => entry.VoucherId == voucherId)?.Date;

    public void OpenVoucher(DaybookVoucherRow row)
    {
        var ids = _entries.Select(entry => entry.VoucherId).Distinct().ToList();
        VoucherRequested?.Invoke(new VoucherNavigationRequest(row.VoucherId, ids, "Daybook"));
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        var (start, end) = ResolveWindow();
        var csv = new CsvDaybookRenderer().Render(
            _entries,
            new ReportRenderContext(session.Settings.Name, session.Settings));
        await ReportExport.ExportAsync(
            $"daybook-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
            $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            [new ReportExportFormat("CSV files", ".csv", csv)]);
    }
}
