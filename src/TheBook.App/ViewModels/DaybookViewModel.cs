using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Contracts;
using TheBook.Core;
using TheBook.Data;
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

    public IReadOnlyList<string> TypeLabels { get; } =
    [
        "All types", "Opening", "Journal", "Receipt", "Payment", "Contra", "Sales", "Purchase",
    ];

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
        // VoucherType values in enum order.
        VoucherType? type = TypeIndex <= 0 ? null : (VoucherType)(TypeIndex - 1);

        IReadOnlyList<DaybookEntry> entries;
        Dictionary<Guid, Account> accountsById;
        try
        {
            entries = await new DaybookService().GetAsync(session, start, end, type, SearchText);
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
        _accountsById = accountsById;
        RebuildRows();
        StatusText = _entries.Count == 0
            ? $"No vouchers {DatePresets.FormatWindow(start, end)}."
            : $"{_entries.Count} voucher{(_entries.Count == 1 ? string.Empty : "s")} · " +
              DatePresets.FormatWindow(start, end) +
              (type is null ? string.Empty : $" of type {type}");
        HasNoVouchers = _entries.Count == 0;
        EmptyStateText = _entries.Count == 0
            ? $"No vouchers {DatePresets.FormatWindow(start, end)}" +
              (type is null ? string.Empty : $" of type {type}") +
              (string.IsNullOrWhiteSpace(SearchText) ? "." : $" matching “{SearchText.Trim()}”.") +
              " Try another window or show all time."
            : string.Empty;
    }

    private void RebuildRows()
    {
        var settings = _shell.Session!.Settings;
        Rows.Clear();

        foreach (var day in _entries.GroupBy(entry => entry.Date))
        {
            long dayDebit = 0;
            long dayCredit = 0;
            foreach (var entry in day)
            {
                dayDebit += entry.DebitMinor;
                dayCredit += entry.CreditMinor;
            }

            Rows.Add(new DaybookHeaderRow(
                day.Key.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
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
                        ? $"{account.Code} {account.Name}"
                        : "(unknown account)";
                    Rows.Add(new DaybookLineRow(
                        label,
                        line.Memo ?? string.Empty,
                        line.AmountMinor < 0 ? ReportFormatting.Amount(-line.AmountMinor, settings) : string.Empty,
                        line.AmountMinor > 0 ? ReportFormatting.Amount(line.AmountMinor, settings) : string.Empty));
                }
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
