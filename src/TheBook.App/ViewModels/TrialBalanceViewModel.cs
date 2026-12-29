using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Contracts;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>
/// The trial balance: Opening / Debit / Credit / Net / Closing columns over the
/// account tree or flat ledger-wise list, group rows rolled up by the report
/// service, a totals row with the balance badge, and per-book display options
/// (zero-row hiding, visible columns, and view mode) persisted with expanded state.
/// Exports always contain the complete report; display options shape the screen only.
/// </summary>
public partial class TrialBalanceViewModel : ReportViewModelBase
{
    private TrialBalanceReport _report = new(
        [],
        new TrialBalanceTotals(0, 0, 0, 0, 0, 0, true));
    private HashSet<Guid> _expanded = [];

    public TrialBalanceViewModel(ShellViewModel shell, ReportPreferencesStore preferences)
        : base(shell, preferences)
    {
    }

    /// <summary>Raised after the tree rows were rebuilt so the page can refresh its tree table.</summary>
    public event Action? TreeRowsChanged;

    /// <summary>The tree-table rows, or null until a report was loaded.</summary>
    public IReadOnlyList<TreeTableRow>? Roots { get; private set; }

    /// <summary>Row-to-account mapping used to persist expansion state.</summary>
    public IReadOnlyDictionary<TreeTableRow, Guid> RowAccounts { get; private set; } =
        new Dictionary<TreeTableRow, Guid>();

    [ObservableProperty]
    public partial string OpeningTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string DebitTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string CreditTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string ClosingTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string NetTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial bool HideZeroRows { get; set; }

    [ObservableProperty]
    public partial bool ShowOpening { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowPeriodDrCr { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowNet { get; set; }

    [ObservableProperty]
    public partial bool ShowClosing { get; set; } = true;

    [ObservableProperty]
    public partial bool LedgerWise { get; set; }

    [ObservableProperty]
    public partial string BalanceBadgeText { get; set; } = string.Empty;

    /// <summary>True when the report is balanced, controlling the badge color.</summary>
    public bool IsBalanced { get; private set; }

    [ObservableProperty]
    public partial Visibility BalancedBadgeVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility UnbalancedBadgeVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial bool IsExportEnabled { get; set; }

    [ObservableProperty]
    public partial string EmptyStateText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility EmptyStateVisibility { get; set; } = Visibility.Collapsed;

    partial void OnBalanceBadgeTextChanged(string value) =>
        OnPropertyChanged(nameof(IsBalanced));

    /// <summary>Readable summary of the active F12 options for the popover and status line.</summary>
    public string OptionsSummaryText
    {
        get
        {
            var columns = new List<string>();
            if (ShowOpening)
            {
                columns.Add("Opening");
            }
            if (ShowPeriodDrCr)
            {
                columns.Add("Dr/Cr");
            }
            if (ShowNet)
            {
                columns.Add("Net");
            }
            if (ShowClosing)
            {
                columns.Add("Closing");
            }

            var columnText = columns.Count == 0 ? "Account only" : string.Join(", ", columns);
            return $"{(LedgerWise ? "Ledger-wise" : "Group-wise")} · " +
                $"{(HideZeroRows ? "Hiding zeros" : "All rows")} · {columnText}";
        }
    }

    private TrialBalanceDisplayOptions DisplayOptions =>
        new(
            HideZeroRows: HideZeroRows,
            ShowOpening: ShowOpening,
            ShowPeriodDrCr: ShowPeriodDrCr,
            ShowNet: ShowNet,
            ShowClosing: ShowClosing,
            LedgerWise: LedgerWise,
            FindQuery: FindText,
            SortMode: SortMode);

    partial void OnHideZeroRowsChanged(bool value) => HandleOptionChanged();

    partial void OnShowOpeningChanged(bool value) => HandleOptionChanged();

    partial void OnShowPeriodDrCrChanged(bool value) => HandleOptionChanged();

    partial void OnShowNetChanged(bool value) => HandleOptionChanged();

    partial void OnShowClosingChanged(bool value) => HandleOptionChanged();

    partial void OnLedgerWiseChanged(bool value) => HandleOptionChanged();

    /// <summary>Alt+L toggles between the grouped tree and the flat ledger-wise view.</summary>
    public void ToggleLedgerWise() => LedgerWise = !LedgerWise;

    protected override int SectionPreset(ReportPreferences preferences) => preferences.TrialBalancePreset;

    protected override DateOnly? SectionCustomStart(ReportPreferences preferences) =>
        preferences.TrialBalanceCustomStart;

    protected override DateOnly? SectionCustomEnd(ReportPreferences preferences) =>
        preferences.TrialBalanceCustomEnd;

    /// <summary>The report's active inclusive date window.</summary>
    public (DateOnly Start, DateOnly End) CurrentWindow => ResolveWindow();

    /// <summary>The date window changed; rebuild the report and remember.</summary>
    protected override void OnFilterChanged() => _ = ApplyWindowAsync();

    public async Task LoadAsync()
    {
        if (_shell.Session is null)
        {
            ErrorText = "Open a book to see its trial balance.";
            Roots = null;
            TreeRowsChanged?.Invoke();
            return;
        }

        var preferences = await LoadPreferencesAsync();
        _expanded = [.. preferences.TrialBalanceExpandedAccounts];
        _suppressPreferenceWrites = true;
        try
        {
            HideZeroRows = preferences.TrialBalanceHideZeroRows;
            ShowOpening = preferences.TrialBalanceShowOpening;
            ShowPeriodDrCr = preferences.TrialBalanceShowPeriodDrCr;
            ShowNet = preferences.TrialBalanceShowNet;
            ShowClosing = preferences.TrialBalanceShowClosing;
            LedgerWise = preferences.TrialBalanceLedgerWise;
        }
        finally
        {
            _suppressPreferenceWrites = false;
        }

        await ReloadAsync();
        RefreshSavedViews(preferences.SavedViews, SavedReportViewTags.TrialBalance);
        MarkReady();
    }

    public string DescribeCurrentView() =>
        ReportFormatting.DescribeSavedView(CaptureCurrentView(string.Empty));

    public SavedReportView CaptureCurrentView(string name)
    {
        var isCustom = (DatePreset)PresetIndex == DatePreset.Custom;
        return new SavedReportView
        {
            Name = name,
            ReportTag = SavedReportViewTags.TrialBalance,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            Preset = PresetIndex,
            CustomStart = isCustom ? StartDate : null,
            CustomEnd = isCustom ? EndDate : null,
            SortIndex = SortIndex,
            HideZeroRows = HideZeroRows,
            ShowOpening = ShowOpening,
            ShowPeriodDrCr = ShowPeriodDrCr,
            ShowNet = ShowNet,
            ShowClosing = ShowClosing,
            LedgerWise = LedgerWise,
        };
    }

    public Task<bool> SaveCurrentViewAsync(string name) =>
        PersistSavedViewAsync(CaptureCurrentView(name));

    public Task<bool> DeleteSavedViewAsync(Guid id) =>
        DeleteSavedViewAsync(id, SavedReportViewTags.TrialBalance);

    public async Task<bool> ApplySavedViewAsync(SavedReportView view)
    {
        if (!SavedReportViews.CanApply(view, SavedReportViewTags.TrialBalance))
        {
            ErrorText = "That saved view does not belong to Trial Balance.";
            return false;
        }

        var session = _shell.Session;
        if (session is null || !Ready)
        {
            return false;
        }

        var preset = ReportFormatting.PresetFromIndex(view.Preset);
        var today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly? customStart = null;
        DateOnly? customEnd = null;

        _suppressPreferenceWrites = true;
        _suppressDateReload = true;
        try
        {
            PresetIndex = (int)preset;
            if (preset == DatePreset.Custom)
            {
                if (SavedReportViews.IsCustomWindowValid(view.CustomStart, view.CustomEnd))
                {
                    StartDate = view.CustomStart!.Value;
                    EndDate = view.CustomEnd!.Value;
                }
                else
                {
                    StartDate = today;
                    EndDate = today;
                }

                customStart = StartDate;
                customEnd = EndDate;
            }
            else
            {
                var (start, end) = ResolvePreset((int)preset);
                StartDate = start;
                EndDate = end;
            }

            HideZeroRows = view.HideZeroRows;
            ShowOpening = view.ShowOpening;
            ShowPeriodDrCr = view.ShowPeriodDrCr;
            ShowNet = view.ShowNet;
            ShowClosing = view.ShowClosing;
            LedgerWise = view.LedgerWise;
            SortIndex = (int)ReportFormatting.SortModeFromIndex(view.SortIndex);
        }
        finally
        {
            _suppressDateReload = false;
            _suppressPreferenceWrites = false;
        }

        OnPropertyChanged(nameof(CustomPickersVisibility));
        IsExportEnabled = false;
        ViewFeedbackText = string.Empty;
        string? preferenceError = null;

        try
        {
            await _preferences.UpdateAsync(
                session.Path,
                preferences => preferences with
                {
                    TrialBalancePreset = (int)preset,
                    TrialBalanceCustomStart = customStart,
                    TrialBalanceCustomEnd = customEnd,
                    TrialBalanceHideZeroRows = HideZeroRows,
                    TrialBalanceShowOpening = ShowOpening,
                    TrialBalanceShowPeriodDrCr = ShowPeriodDrCr,
                    TrialBalanceShowNet = ShowNet,
                    TrialBalanceShowClosing = ShowClosing,
                    TrialBalanceLedgerWise = LedgerWise,
                });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            preferenceError = "The restored view settings could not be saved: " + exception.Message;
        }

        var reloaded = await ReloadAsync();
        if (reloaded && preferenceError is not null)
        {
            ErrorText = preferenceError;
        }

        if (reloaded && preferenceError is null)
        {
            ViewFeedbackText = $"Applied view \"{view.Name}\".";
            return true;
        }

        return false;
    }

    /// <summary>Applies the current window (and remembers it) and rebuilds the report.</summary>
    public async Task ApplyWindowAsync()
    {
        if (_shell.Session is null || !Ready)
        {
            return;
        }

        IsExportEnabled = false;

        if (!_suppressPreferenceWrites)
        {
            var custom = (DatePreset)PresetIndex == DatePreset.Custom;
            await _preferences.UpdateAsync(
                _shell.Session.Path,
                preferences => preferences with
                {
                    TrialBalancePreset = PresetIndex,
                    TrialBalanceCustomStart = custom ? StartDate : null,
                    TrialBalanceCustomEnd = custom ? EndDate : null,
                });
        }

        await ReloadAsync();
    }

    private async Task<bool> ReloadAsync()
    {
        var generation = BeginReload();
        var session = _shell.Session!;
        ErrorText = string.Empty;
        IsExportEnabled = false;

        var (start, end) = ResolveWindow();
        TrialBalanceReport report;
        try
        {
            report = await new TrialBalanceService().BuildAsync(session, start, end);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (IsLatestReload(generation))
            {
                ErrorText = "The trial balance could not be built: " + exception.Message;
            }

            return false;
        }

        if (!IsLatestReload(generation))
        {
            return false;
        }

        _report = report;
        RebuildTree(session);
        UpdateTotals(session.Settings);
        UpdateStatusText(start, end);
        IsExportEnabled = IsLatestReload(generation);
        TreeRowsChanged?.Invoke();
        return true;
    }

    private void RebuildTree(BookSession session)
    {
        var tree = TrialBalanceTreeBuilder.Build(
            _report.Rows,
            session.Settings,
            _expanded,
            CultureInfo.CurrentCulture,
            DisplayOptions);
        Roots = tree.Roots;
        RowAccounts = tree.AccountIds;
        UpdateEmptyState();
        OnPropertyChanged(nameof(OptionsSummaryText));
    }

    private void UpdateEmptyState()
    {
        var noMatches = Roots is not { Count: > 0 } && !string.IsNullOrWhiteSpace(FindText);
        EmptyStateText = noMatches ? $"No rows match \"{FindText.Trim()}\"." : string.Empty;
        EmptyStateVisibility = noMatches ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnFindStateChanged()
    {
        if (!Ready || _shell.Session is null)
        {
            return;
        }

        var session = _shell.Session;
        RebuildTree(session);
        var (start, end) = ResolveWindow();
        UpdateStatusText(start, end);
        TreeRowsChanged?.Invoke();
    }

    private void UpdateStatusText(DateOnly start, DateOnly end)
    {
        var shown = CountRows(Roots);
        var total = _report.Rows.Count;
        var findActive = !string.IsNullOrWhiteSpace(FindText);
        var countText = shown == total && !findActive
            ? $"{total} row{(total == 1 ? string.Empty : "s")}"
            : $"{shown} of {total} rows";
        StatusText = $"{countText} · {DatePresets.FormatWindow(start, end)} · {OptionsSummaryText}";
    }

    private static int CountRows(IReadOnlyList<TreeTableRow>? rows)
    {
        if (rows is null)
        {
            return 0;
        }

        var count = 0;
        foreach (var row in rows)
        {
            count += 1 + CountRows(row.Children);
        }

        return count;
    }

    private void HandleOptionChanged()
    {
        if (_suppressPreferenceWrites || !Ready || _shell.Session is null)
        {
            return;
        }

        var session = _shell.Session;
        RebuildTree(session);
        var (start, end) = ResolveWindow();
        UpdateStatusText(start, end);
        TreeRowsChanged?.Invoke();
        _ = PersistOptionsAsync(session);
    }

    private async Task PersistOptionsAsync(BookSession session)
    {
        try
        {
            await _preferences.UpdateAsync(
                session.Path,
                preferences => preferences with
                {
                    TrialBalanceHideZeroRows = HideZeroRows,
                    TrialBalanceShowOpening = ShowOpening,
                    TrialBalanceShowPeriodDrCr = ShowPeriodDrCr,
                    TrialBalanceShowNet = ShowNet,
                    TrialBalanceShowClosing = ShowClosing,
                    TrialBalanceLedgerWise = LedgerWise,
                });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "The trial balance options could not be saved: " + exception.Message;
        }
    }

    private void UpdateTotals(BookSettings settings)
    {
        var totals = _report.Totals;
        OpeningTotalsText = ReportFormatting.Pair(totals.OpeningDebitMinor, totals.OpeningCreditMinor, settings);
        DebitTotalsText = totals.DebitMinor == 0 ? "\u2014" : ReportFormatting.Amount(totals.DebitMinor, settings);
        CreditTotalsText = totals.CreditMinor == 0 ? "\u2014" : ReportFormatting.Amount(totals.CreditMinor, settings);
        NetTotalsText = ReportFormatting.Net(totals.DebitMinor, totals.CreditMinor, settings);
        ClosingTotalsText = ReportFormatting.Pair(totals.ClosingDebitMinor, totals.ClosingCreditMinor, settings);

        IsBalanced = totals.IsBalanced;
        BalanceBadgeText = totals.IsBalanced ? "Balanced" : "Out of balance";
        BalancedBadgeVisibility = totals.IsBalanced ? Visibility.Visible : Visibility.Collapsed;
        UnbalancedBadgeVisibility = totals.IsBalanced ? Visibility.Collapsed : Visibility.Visible;
        OnPropertyChanged(nameof(IsBalanced));
    }

    /// <summary>
    /// The tree table invokes this when the user expands or collapses a group
    /// row; the new state is persisted per book so it survives restarts.
    /// </summary>
    [RelayCommand]
    private void ToggleGroup(TreeTableRow? row)
    {
        if (row is null || !RowAccounts.TryGetValue(row, out var accountId))
        {
            return;
        }

        if (!_expanded.Remove(accountId))
        {
            _ = _expanded.Add(accountId);
        }

        PersistExpansion();
    }

    /// <summary>
    /// Applies a bulk expand/collapse-all gesture to the persisted group set,
    /// so reloading the report restores the same level of detail.
    /// </summary>
    public void SetAllExpanded(bool expanded)
    {
        if (expanded)
        {
            _expanded = [.. RowAccounts
                .Where(pair => pair.Key.IsGroup)
                .Select(pair => pair.Value)];
        }
        else
        {
            _expanded.Clear();
        }

        PersistExpansion();
    }

    private void PersistExpansion()
    {
        var session = _shell.Session;
        if (session is not null)
        {
            _ = _preferences.UpdateAsync(
                session.Path,
                preferences => preferences with
                {
                    TrialBalanceExpandedAccounts = [.. _expanded],
                });
        }
    }

    private string PeriodText(DateOnly start, DateOnly end) =>
        DatePresets.FormatWindow(start, end);

    /// <summary>Exports the report as CSV.</summary>
    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (!IsExportEnabled)
        {
            return;
        }

        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        try
        {
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var suggested = $"trial-balance-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportAsync(
                suggested,
                [
                    new ReportExportFormat(
                        "CSV files",
                        ".csv",
                        new CsvTrialBalanceRenderer().Render(_report, context)),
                ]);
        }
        catch (Exception exception)
        {
            ErrorText = "The trial balance could not be exported: " + exception.Message;
        }
    }

    /// <summary>Exports the report as Excel.</summary>
    [RelayCommand]
    private async Task ExportExcelAsync()
    {
        if (!IsExportEnabled)
        {
            return;
        }

        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        try
        {
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var document = ReportDocumentBuilder.ForTrialBalance(_report, context);
            var bytes = new XlsxReportRenderer().Render(document);
            var suggested = $"trial-balance-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportBytesAsync(suggested, ".xlsx", "Excel files", bytes);
        }
        catch (Exception exception)
        {
            ErrorText = "The trial balance could not be exported: " + exception.Message;
        }
    }

    /// <summary>Exports the report as PDF.</summary>
    [RelayCommand]
    private async Task ExportPdfAsync()
    {
        if (!IsExportEnabled)
        {
            return;
        }

        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        try
        {
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var document = ReportDocumentBuilder.ForTrialBalance(_report, context);
            var bytes = new PdfReportRenderer().Render(document);
            var suggested = $"trial-balance-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportBytesAsync(suggested, ".pdf", "PDF files", bytes);
        }
        catch (Exception exception)
        {
            ErrorText = "The trial balance could not be exported: " + exception.Message;
        }
    }

    /// <summary>Exports the report as JSON.</summary>
    [RelayCommand]
    private async Task ExportJsonAsync()
    {
        if (!IsExportEnabled)
        {
            return;
        }

        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        try
        {
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var suggested = $"trial-balance-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportAsync(
                suggested,
                [
                    new ReportExportFormat(
                        "JSON files",
                        ".json",
                        new JsonTrialBalanceRenderer().Render(_report, context)),
                ]);
        }
        catch (Exception exception)
        {
            ErrorText = "The trial balance could not be exported: " + exception.Message;
        }
    }
}
