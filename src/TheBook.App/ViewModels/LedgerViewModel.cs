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

/// <summary>A tree item for the ledger's account picker; inactive accounts are labelled.</summary>
public sealed record LedgerAccountItem(Account Account, string Label, IReadOnlyList<LedgerAccountItem> Children)
{
    public override string ToString() => Label;
}

/// <summary>
/// The ledger: an account tree on the left and the account statement on the
/// right, with opening balance, running balances, closing balance, and
/// click-through to the voucher detail page.
/// </summary>
public partial class LedgerViewModel : ReportViewModelBase
{
    private LedgerReport _report = new(Guid.Empty, 0, [], 0);

    public LedgerViewModel(ShellViewModel shell, ReportPreferencesStore preferences)
        : base(shell, preferences)
    {
    }

    /// <summary>Raised so the page navigates to the voucher detail page with the statement list context.</summary>
    public event Action<VoucherNavigationRequest>? VoucherRequested;

    /// <summary>Raised after the statement was rebuilt so the page can refresh its tree table.</summary>
    public event Action? StatementChanged;

    /// <summary>Raised by the page to record an audit note; returns the saved note, or null on cancel.</summary>
    public event Func<DateOnly, Guid, Task<AuditNote?>>? AddNoteRequested;

    private IReadOnlyList<AuditNote> _notes = [];
    private bool _loadingCurrencyFilters;

    public ObservableCollection<CurrencyFilterOption> CurrencyFilters { get; } = [];

    [ObservableProperty]
    public partial CurrencyFilterOption? SelectedCurrencyFilter { get; set; }

    partial void OnSelectedCurrencyFilterChanged(CurrencyFilterOption? value)
    {
        if (!_loadingCurrencyFilters && Ready && _shell.Session is not null && SelectedAccountItem is not null)
        {
            _ = LoadStatementAsync();
        }
    }

    /// <summary>Shows audit-note rows interleaved in the statement; on by default.</summary>
    [ObservableProperty]
    public partial bool ShowNotes { get; set; } = true;

    partial void OnShowNotesChanged(bool value)
    {
        if (_shell.Session is not null && HasStatementAccount)
        {
            BuildStatementRows(_shell.Session.Settings);
            StatementChanged?.Invoke();
        }
    }

    /// <summary>True only when a posting account (not a group) is selected for a statement.</summary>
    public bool HasStatementAccount => SelectedAccountItem is { Account.IsGroup: false };

    /// <summary>Page heading: the open ledger's name, or "Ledger" before one is chosen.</summary>
    public string LedgerTitle => SelectedAccountItem is { Account.IsGroup: false } item
        ? item.Account.Name
        : "Ledger";

    /// <summary>Small subtitle under the ledger heading that explains the selection state.</summary>
    public string LedgerSubtitle => SelectedAccountItem is { Account.IsGroup: false }
        ? "Ledger statement"
        : "Choose a ledger account from the list to view its statement.";

    public ObservableCollection<LedgerAccountItem> AccountRoots { get; } = [];

    [ObservableProperty]
    public partial LedgerAccountItem? SelectedAccountItem { get; set; }

    /// <summary>Text typed in the ledger account search box.</summary>
    [ObservableProperty]
    public partial string AccountSearchText { get; set; } = string.Empty;

    /// <summary>Flat results shown when <see cref="AccountSearchText"/> is non-empty.</summary>
    public ObservableCollection<LedgerAccountItem> SearchResults { get; } = [];

    /// <summary>Count / no-match line for the account search.</summary>
    [ObservableProperty]
    public partial string AccountSearchStatusText { get; set; } = string.Empty;

    public bool IsAccountSearchActive => !string.IsNullOrWhiteSpace(AccountSearchText);

    public bool IsAccountTreeVisible => !IsAccountSearchActive;

    /// <summary>The statement rows for the tree table; null until an account is chosen.</summary>
    public IReadOnlyList<TreeTableRow>? StatementRoots { get; private set; }

    /// <summary>Row-to-voucher mapping so a row click opens the voucher detail page.</summary>
    public IReadOnlyDictionary<TreeTableRow, Guid> RowVouchers { get; private set; } =
        new Dictionary<TreeTableRow, Guid>();

    /// <summary>Row-to-audit-note mapping; note rows open the read-only detail dialog.</summary>
    public IReadOnlyDictionary<TreeTableRow, AuditNote> RowNotes { get; private set; } =
        new Dictionary<TreeTableRow, AuditNote>();

    [ObservableProperty]
    public partial string OpeningText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ClosingText { get; set; } = string.Empty;

    protected override int SectionPreset(ReportPreferences preferences) => preferences.LedgerPreset;

    protected override DateOnly? SectionCustomStart(ReportPreferences preferences) => preferences.LedgerCustomStart;

    protected override DateOnly? SectionCustomEnd(ReportPreferences preferences) => preferences.LedgerCustomEnd;

    /// <summary>The date window changed; reload the statement and remember.</summary>
    protected override void OnFilterChanged() => _ = ApplyWindowAsync();

    public async Task LoadAsync(LedgerNavigationRequest? request = null)
    {
        if (_shell.Session is null)
        {
            ErrorText = "Open a book to see its ledger.";
            AccountRoots.Clear();
            StatementRoots = null;
            return;
        }

        var preferences = await LoadPreferencesAsync();
        await LoadAccountsAsync();
        await LoadCurrencyFiltersAsync();

        // A drill-down request can carry its own window and account without
        // overwriting the saved ledger preferences.
        LedgerAccountItem? target = null;
        if (request is not null)
        {
            if (request.StartDate is DateOnly start && request.EndDate is DateOnly end)
            {
                _suppressPreferenceWrites = true;
                try
                {
                    if (start == DateOnly.MinValue && end == DateOnly.MaxValue)
                    {
                        PresetIndex = (int)DatePreset.AllTime;
                    }
                    else
                    {
                        PresetIndex = (int)DatePreset.Custom;
                        StartDate = start;
                        EndDate = end;
                    }
                }
                finally
                {
                    _suppressPreferenceWrites = false;
                }
            }

            target = FindItem(AccountRoots, request.AccountId);
        }
        else if (preferences.LedgerAccountId is Guid savedId)
        {
            // Restore the account the user was looking at in the previous session.
            target = FindItem(AccountRoots, savedId);
        }

        if (target is not null)
        {
            _suppressPreferenceWrites = true;
            try
            {
                SelectedAccountItem = target;
            }
            finally
            {
                _suppressPreferenceWrites = false;
            }
        }

        await LoadStatementAsync();
        MarkReady();
    }

    private async Task LoadAccountsAsync()
    {
        var accounts = await new AccountRepository(_shell.Session!).GetAllAsync();

        AccountRoots.Clear();
        foreach (var node in CoatTree.Build(accounts))
        {
            AccountRoots.Add(ToItem(node));
        }

        UpdateSearchResults();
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
            // Keep "All currencies" available even if the currency master cannot be read.
            CurrencyFilters.Clear();
            CurrencyFilters.Add(new CurrencyFilterOption("All currencies", null));
            SelectedCurrencyFilter = CurrencyFilters[0];
        }
        finally
        {
            _loadingCurrencyFilters = false;
        }
    }

    private static LedgerAccountItem ToItem(AccountNode node)
    {
        var children = node.Children.Select(ToItem).ToList();
        var baseLabel = node.Account.IsGroup
            ? $"{node.Account.Name} (group)"
            : node.Account.Name;
        var label = node.Account.IsActive
            ? baseLabel
            : $"{baseLabel} (inactive)";
        return new LedgerAccountItem(node.Account, label, children);
    }

    private static LedgerAccountItem? FindItem(
        IEnumerable<LedgerAccountItem> items,
        Guid accountId)
    {
        foreach (var item in items)
        {
            if (item.Account.Id == accountId)
            {
                return item;
            }

            var found = FindItem(item.Children, accountId);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Applies the current window (and remembers it) and rebuilds the statement.</summary>
    public async Task ApplyWindowAsync()
    {
        if (_shell.Session is null || !Ready)
        {
            return;
        }

        if (!_suppressPreferenceWrites)
        {
            var custom = (DatePreset)PresetIndex == DatePreset.Custom;
            await _preferences.UpdateAsync(
                _shell.Session.Path,
                preferences => preferences with
                {
                    LedgerPreset = PresetIndex,
                    LedgerCustomStart = custom ? StartDate : null,
                    LedgerCustomEnd = custom ? EndDate : null,
                });
        }

        await LoadStatementAsync();
    }

    partial void OnSelectedAccountItemChanged(LedgerAccountItem? value)
    {
        OnPropertyChanged(nameof(HasStatementAccount));
        OnPropertyChanged(nameof(LedgerTitle));
        OnPropertyChanged(nameof(LedgerSubtitle));
        AddAuditNoteCommand.NotifyCanExecuteChanged();
        if (value is null || _suppressPreferenceWrites)
        {
            return;
        }

        _ = SaveSelectionAsync();
        _ = LoadStatementAsync();
    }

    /// <summary>
    /// Selects an account and awaits its statement without racing the setter's
    /// own fire-and-forget load. Used by keyboard search selection.
    /// </summary>
    public async Task<bool> OpenAccountAsync(LedgerAccountItem? item, bool remember = true)
    {
        if (item is null)
        {
            return false;
        }

        var previousSuppress = _suppressPreferenceWrites;
        _suppressPreferenceWrites = true;
        try
        {
            SelectedAccountItem = item;
        }
        finally
        {
            _suppressPreferenceWrites = previousSuppress;
        }

        if (remember)
        {
            await SaveSelectionAsync();
        }

        await LoadStatementAsync();
        return true;
    }

    /// <summary>Opens the first ranked search result and awaits the statement.</summary>
    public async Task<bool> OpenFirstSearchResultAsync()
    {
        if (SearchResults.Count == 0)
        {
            return false;
        }

        return await OpenAccountAsync(SearchResults[0]);
    }

    partial void OnAccountSearchTextChanged(string value)
    {
        UpdateSearchResults();
        OnPropertyChanged(nameof(IsAccountSearchActive));
        OnPropertyChanged(nameof(IsAccountTreeVisible));
    }

    private void UpdateSearchResults()
    {
        SearchResults.Clear();
        if (string.IsNullOrWhiteSpace(AccountSearchText))
        {
            AccountSearchStatusText = string.Empty;
            return;
        }

        var all = Flatten(AccountRoots).ToList();
        var byId = all.ToDictionary(item => item.Account.Id);
        var totalMatches = all.Count(item => AccountSearch.Matches(item.Account, AccountSearchText));
        // Posting accounts rank ahead of groups so Enter on "cash" selects the
        // posting account instead of an empty group statement.
        var matched = AccountSearch.Filter(all.Select(item => item.Account), AccountSearchText)
            .OrderBy(account => account.IsGroup ? 1 : 0)
            .ToList();
        foreach (var account in matched)
        {
            if (byId.TryGetValue(account.Id, out var item))
            {
                SearchResults.Add(item);
            }
        }

        AccountSearchStatusText = SearchResults.Count == 0
            ? "No matching accounts"
            : totalMatches > SearchResults.Count
                ? $"50+ matches (showing first 50)"
                : SearchResults.Count == 1
                    ? "1 match"
                    : $"{SearchResults.Count} matches";
    }

    private static IEnumerable<LedgerAccountItem> Flatten(IEnumerable<LedgerAccountItem> items)
    {
        foreach (var item in items)
        {
            yield return item;
            foreach (var child in Flatten(item.Children))
            {
                yield return child;
            }
        }
    }

    /// <summary>Loads the statement for the first matching account (Enter in search).</summary>
    public void LoadFirstSearchResult()
    {
        if (SearchResults.Count == 0)
        {
            return;
        }

        var first = SearchResults[0];
        if (ReferenceEquals(SelectedAccountItem, first))
        {
            _ = LoadStatementAsync();
        }
        else
        {
            SelectedAccountItem = first;
        }
    }

    private async Task SaveSelectionAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        await _preferences.UpdateAsync(
            session.Path,
            preferences => preferences with { LedgerAccountId = SelectedAccountItem?.Account.Id });
    }

    public async Task LoadStatementAsync()
    {
        var generation = BeginReload();
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        ErrorText = string.Empty;
        var account = SelectedAccountItem?.Account;
        if (account is null)
        {
            StatusText = "Select an account from the tree to see its statement.";
            _notes = [];
            RowNotes = new Dictionary<TreeTableRow, AuditNote>();
            StatementRoots = null;
            OpeningText = string.Empty;
            ClosingText = string.Empty;
            StatementChanged?.Invoke();
            return;
        }

        if (account.IsGroup)
        {
            StatusText = $"{account.Name} is a group; groups have no postings. " +
                "Select a posting account for its statement.";
            _notes = [];
            RowNotes = new Dictionary<TreeTableRow, AuditNote>();
            StatementRoots = null;
            OpeningText = string.Empty;
            ClosingText = string.Empty;
            StatementChanged?.Invoke();
            return;
        }

        var (start, end) = ResolveWindow();
        LedgerReport report;
        IReadOnlyList<AuditNote> notes;
        try
        {
            report = await new LedgerService().GetAsync(
                session, account.Id, start, end, currencyCode: SelectedCurrencyFilter?.Code);
            // Notes have zero ledger impact; they are fetched only to interleave
            // read-only rows in the statement window.
            notes = (await new AuditNoteRepository(session).GetByAccountAsync(account.Id))
                .Where(note => note.Date >= start && note.Date <= end)
                .OrderBy(note => note.Date)
                .ThenBy(note => note.CreatedAt)
                .ThenBy(note => note.Number, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (IsLatestReload(generation))
            {
                ErrorText = "The ledger could not be read: " + exception.Message;
            }

            return;
        }

        if (!IsLatestReload(generation))
        {
            return;
        }

        _report = report;
        _notes = notes;
        OpeningText = ReportFormatting.Balance(_report.OpeningMinor, session.Settings);
        ClosingText = ReportFormatting.Balance(_report.ClosingMinor, session.Settings);
        BuildStatementRows(session.Settings);
        StatusText = _report.Lines.Count == 0
            ? $"No vouchers touch {account.Name} in this window."
            : $"{_report.Lines.Count} entr{(_report.Lines.Count == 1 ? "y" : "ies")} " +
              DatePresets.FormatWindow(start, end) + ". " +
              "Enter a row to open its voucher.";
        StatementChanged?.Invoke();
    }
    private void BuildStatementRows(BookSettings settings)
    {
        var voucherRows = new List<(DateOnly Date, TreeTableRow Row)>(_report.Lines.Count);
        var vouchers = new Dictionary<TreeTableRow, Guid>();
        foreach (var line in _report.Lines)
        {
            var row = new TreeTableRow(
                Level: 0,
                IsGroup: false,
                IsExpanded: false,
                Cells:
                [
                    line.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                    line.Type.ToString(),
                    line.Number,
                    line.Narration ?? string.Empty,
                    line.DebitMinor == 0 ? "\u2014" : ReportFormatting.Amount(line.DebitMinor, settings),
                    line.CreditMinor == 0 ? "\u2014" : ReportFormatting.Amount(line.CreditMinor, settings),
                    ReportFormatting.Balance(line.RunningMinor, settings),
                ]);
            voucherRows.Add((line.Date, row));
            vouchers[row] = line.VoucherId;
        }

        var rows = new List<TreeTableRow>(voucherRows.Select(entry => entry.Row));
        var rowNotes = new Dictionary<TreeTableRow, AuditNote>();
        if (ShowNotes)
        {
            // Interleave notes chronologically, after voucher rows on the same
            // date. Amount cells stay dashed: a note never moves a balance.
            var index = 0;
            foreach (var note in _notes)
            {
                while (index < voucherRows.Count && voucherRows[index].Date <= note.Date)
                {
                    index++;
                }

                var row = new TreeTableRow(
                    Level: 0,
                    IsGroup: false,
                    IsExpanded: false,
                    Cells:
                    [
                        note.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                        "Note",
                        note.Number,
                        "\u2022 [" + AuditReasonCodes.DisplayLabel(note.Reason) + "] " + note.Narrative,
                        "\u2014",
                        "\u2014",
                        "\u2014",
                    ]);
                rows.Insert(index, row);
                voucherRows.Insert(index, (note.Date, row));
                index++;
                rowNotes[row] = note;
            }
        }

        StatementRoots = rows;
        RowVouchers = vouchers;
        RowNotes = rowNotes;
    }

    /// <summary>Opens the audit-note dialog for the selected account; returns the saved note.</summary>
    [RelayCommand(CanExecute = nameof(HasStatementAccount))]
    public async Task<AuditNote?> AddAuditNoteAsync()
    {
        var account = SelectedAccountItem?.Account;
        if (account is null || account.IsGroup || AddNoteRequested is null)
        {
            return null;
        }

        var (start, end) = ResolveWindow();
        var today = DateOnly.FromDateTime(DateTime.Now);
        var date = today < start ? start : today > end ? end : today;
        var note = await AddNoteRequested(date, account.Id);
        if (note is not null)
        {
            await LoadStatementAsync();
            StatusText = $"Audit note {note.Number} added. Notes never affect balances.";
            StatementChanged?.Invoke();
        }

        return note;
    }

    public void OpenVoucher(TreeTableRow row)
    {
        if (RowVouchers.TryGetValue(row, out var voucherId))
        {
            var ids = _report.Lines.Select(line => line.VoucherId).Distinct().ToList();
            var accountLabel = SelectedAccountItem?.Label ?? "Ledger";
            VoucherRequested?.Invoke(new VoucherNavigationRequest(
                voucherId,
                ids,
                $"Ledger · {accountLabel}"));
        }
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
        var csv = new CsvLedgerRenderer().Render(
            _report,
            new ReportRenderContext(session.Settings.Name, session.Settings));
        await ReportExport.ExportAsync(
            $"ledger-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
            $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            [new ReportExportFormat("CSV files", ".csv", csv)]);
    }
}
