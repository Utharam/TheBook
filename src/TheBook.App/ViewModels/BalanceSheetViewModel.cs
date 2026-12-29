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
/// The balance sheet: assets, liabilities, and equity as of a chosen date, including
/// display-only prior and current retained earnings, plus totals, a balance badge,
/// and per-book display options (zero-row hiding and common-size percentage of total
/// assets). Exports always contain the complete report; display options shape the
/// screen only.
/// </summary>
public partial class BalanceSheetViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly ReportPreferencesStore _preferences;
    private BalanceSheetReport _report = new([], new BalanceSheetTotals(0, 0, 0, true));
    private HashSet<Guid> _expanded = [];
    private bool _suppressReload;
    private bool _suppressOptionWrites;
    private bool _ready;
    private int _reloadGeneration;

    public BalanceSheetViewModel(ShellViewModel shell, ReportPreferencesStore preferences)
    {
        _shell = shell;
        _preferences = preferences;
    }

    /// <summary>Raised after the tree rows were rebuilt so the page can refresh its tree table.</summary>
    public event Action? TreeRowsChanged;

    /// <summary>The tree-table rows, or null until a report was loaded.</summary>
    public IReadOnlyList<TreeTableRow>? Roots { get; private set; }

    /// <summary>Row-to-account mapping used to persist expansion state.</summary>
    public IReadOnlyDictionary<TreeTableRow, Guid> RowAccounts { get; private set; } =
        new Dictionary<TreeTableRow, Guid>();

    /// <summary>How each tree row should behave when activated (ledger, P&amp;L, or nothing).</summary>
    public IReadOnlyDictionary<TreeTableRow, BalanceSheetRowAction> RowActions { get; private set; } =
        new Dictionary<TreeTableRow, BalanceSheetRowAction>();

    [ObservableProperty]
    public partial DateTimeOffset AsOf { get; set; } = DateTimeOffset.Now;

    [ObservableProperty]
    public partial string AssetsTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string LiabilitiesTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string EquityTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string AssetsCommonSizeText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string LiabilitiesCommonSizeText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string EquityCommonSizeText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial bool HideZeroRows { get; set; }

    [ObservableProperty]
    public partial bool ShowCommonSize { get; set; }

    [ObservableProperty]
    public partial string BalanceBadgeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility BalancedBadgeVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility UnbalancedBadgeVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    /// <summary>Hides the error slot entirely when there is nothing to show.</summary>
    public Visibility ErrorTextVisibility =>
        string.IsNullOrWhiteSpace(ErrorText) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnErrorTextChanged(string value) =>
        OnPropertyChanged(nameof(ErrorTextVisibility));

    [ObservableProperty]
    public partial bool IsExportEnabled { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ViewFeedbackText { get; set; } = string.Empty;

    public Visibility ViewFeedbackVisibility =>
        string.IsNullOrWhiteSpace(ViewFeedbackText) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnViewFeedbackTextChanged(string value) =>
        OnPropertyChanged(nameof(ViewFeedbackVisibility));

    /// <summary>Raised when the saved-views list for the balance sheet changes.</summary>
    public event Action? SavedViewsChanged;

    /// <summary>Saved views belonging to the balance sheet, ordered by name.</summary>
    public IReadOnlyList<SavedViewItem> SavedViews { get; private set; } = [];

    /// <summary>Total saved views across all reports in the current book (for the 50-view cap).</summary>
    public int TotalSavedViewCount { get; private set; }

    public bool IsSavedViewsAtCapacity =>
        TotalSavedViewCount >= SavedReportViews.MaxViewsPerBook;

    public IReadOnlyList<string> SavedViewNames =>
        SavedViews.Select(item => item.Name).ToList();

    public bool HasBook => _shell.Session is not null;

    [ObservableProperty]
    public partial string EmptyStateText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility EmptyStateVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>Whether the inline Find bar is expanded on the screen.</summary>
    [ObservableProperty]
    public partial bool IsFindBarOpen { get; set; }

    public Visibility FindBarVisibility =>
        IsFindBarOpen ? Visibility.Visible : Visibility.Collapsed;

    partial void OnIsFindBarOpenChanged(bool value) =>
        OnPropertyChanged(nameof(FindBarVisibility));

    /// <summary>Session-only account code/name filter for the rendered tree.</summary>
    [ObservableProperty]
    public partial string FindText { get; set; } = string.Empty;

    /// <summary>Session-only sort choice index (see <see cref="SortLabels"/>).</summary>
    [ObservableProperty]
    public partial int SortIndex { get; set; }

    public IReadOnlyList<string> SortLabels => ReportFormatting.SortLabels;

    public ReportSortMode SortMode => ReportFormatting.SortModeFromIndex(SortIndex);

    partial void OnFindTextChanged(string value) => HandleFindChanged();

    partial void OnSortIndexChanged(int value)
    {
        OnPropertyChanged(nameof(SortMode));
        if (!_suppressOptionWrites)
        {
            HandleFindChanged();
        }
    }

    /// <summary>Clears the account filter text without closing the Find bar.</summary>
    [RelayCommand]
    public void ClearFind() => FindText = string.Empty;

    /// <summary>Clears any filter and collapses the Find bar.</summary>
    [RelayCommand]
    public void CloseFind()
    {
        FindText = string.Empty;
        IsFindBarOpen = false;
    }

    public bool IsBalanced { get; private set; }

    /// <summary>Readable summary of the active F12 options for the popover and status line.</summary>
    public string OptionsSummaryText =>
        $"{(HideZeroRows ? "Hiding zeros" : "All rows")} · " +
        $"{(ShowCommonSize ? "Common-size % of total assets" : "Amounts only")}";

    private BalanceSheetDisplayOptions DisplayOptions =>
        new(
            HideZeroRows: HideZeroRows,
            ShowCommonSize: ShowCommonSize,
            FindQuery: FindText,
            SortMode: SortMode);

    partial void OnHideZeroRowsChanged(bool value) => HandleOptionChanged();

    partial void OnShowCommonSizeChanged(bool value) => HandleOptionChanged();

    /// <summary>The ledger window for a balance-sheet drill-down: books start through the as-of date.</summary>
    public (DateOnly Start, DateOnly End) CurrentWindow
    {
        get
        {
            var start = _shell.Session?.Settings.BooksStartDate ?? DateOnly.MinValue;
            if (start == default || start == DateOnly.MinValue)
            {
                start = DateOnly.MinValue;
            }

            return (start, DateOnly.FromDateTime(AsOf.Date));
        }
    }

    partial void OnAsOfChanged(DateTimeOffset value)
    {
        if (_suppressReload || !_ready)
        {
            return;
        }

        _ = ApplyAsOfAsync();
    }

    public async Task LoadAsync()
    {
        if (_shell.Session is null)
        {
            ErrorText = "Open a book to see its balance sheet.";
            Roots = null;
            TreeRowsChanged?.Invoke();
            return;
        }

        var preferences = await _preferences.LoadAsync(_shell.Session.Path);
        _expanded = [.. preferences.BalanceSheetExpandedAccounts];
        _suppressOptionWrites = true;
        try
        {
            HideZeroRows = preferences.BalanceSheetHideZeroRows;
            ShowCommonSize = preferences.BalanceSheetShowCommonSize;
        }
        finally
        {
            _suppressOptionWrites = false;
        }

        _suppressReload = true;
        try
        {
            var asOf = preferences.BalanceSheetAsOf ?? DateOnly.FromDateTime(DateTime.Now);
            AsOf = new DateTimeOffset(asOf.Year, asOf.Month, asOf.Day, 0, 0, 0, TimeSpan.Zero);
        }
        finally
        {
            _suppressReload = false;
        }

        await ReloadAsync();
        RefreshSavedViews(preferences.SavedViews);
        _ready = true;
    }

    private void RefreshSavedViews(IReadOnlyList<SavedReportView>? allViews)
    {
        var nonNull = (allViews ?? []).Where(v => v is not null).ToList();
        TotalSavedViewCount = nonNull.Count;
        SavedViews = SavedReportViews.ForReport(nonNull, SavedReportViewTags.BalanceSheet)
            .Select(view => new SavedViewItem(
                view.Id,
                view.Name,
                ReportFormatting.DescribeSavedView(view),
                view))
            .ToList();
        OnPropertyChanged(nameof(SavedViews));
        OnPropertyChanged(nameof(TotalSavedViewCount));
        OnPropertyChanged(nameof(IsSavedViewsAtCapacity));
        OnPropertyChanged(nameof(SavedViewNames));
        SavedViewsChanged?.Invoke();
    }

    public string DescribeCurrentView() =>
        ReportFormatting.DescribeSavedView(CaptureCurrentView(string.Empty));

    public SavedReportView CaptureCurrentView(string name) =>
        new()
        {
            Name = name,
            ReportTag = SavedReportViewTags.BalanceSheet,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            AsOf = DateOnly.FromDateTime(AsOf.Date),
            SortIndex = SortIndex,
            HideZeroRows = HideZeroRows,
            ShowCommonSize = ShowCommonSize,
        };

    public async Task<bool> SaveCurrentViewAsync(string name)
    {
        var session = _shell.Session;
        if (session is null || !_ready)
        {
            return false;
        }

        var candidate = CaptureCurrentView(name);
        SavedViewUpsertResult? outcome = null;
        IReadOnlyList<SavedReportView>? updatedAll = null;
        try
        {
            await _preferences.UpdateAsync(
                session.Path,
                preferences =>
                {
                    outcome = SavedReportViews.Upsert(preferences.SavedViews, candidate);
                    updatedAll = outcome.Updated;
                    return outcome.Succeeded
                        ? preferences with { SavedViews = outcome.Updated }
                        : preferences;
                });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "The saved view could not be stored: " + exception.Message;
            return false;
        }

        if (outcome is null || !outcome.Succeeded || outcome.Saved is null)
        {
            ErrorText = outcome?.Error ?? "The saved view could not be saved.";
            return false;
        }

        ErrorText = string.Empty;
        RefreshSavedViews(updatedAll);
        ViewFeedbackText = outcome.Overwritten
            ? $"Updated view \"{outcome.Saved.Name}\"."
            : $"Saved view \"{outcome.Saved.Name}\".";
        return true;
    }

    public async Task<bool> DeleteSavedViewAsync(Guid id)
    {
        var session = _shell.Session;
        if (session is null || !_ready)
        {
            return false;
        }

        var removed = false;
        string? removedName = null;
        IReadOnlyList<SavedReportView>? updatedAll = null;
        try
        {
            await _preferences.UpdateAsync(
                session.Path,
                preferences =>
                {
                    removedName = preferences.SavedViews
                        .FirstOrDefault(v =>
                            v is not null &&
                            v.Id == id &&
                            string.Equals(v.ReportTag, SavedReportViewTags.BalanceSheet, StringComparison.Ordinal))
                        ?.Name;
                    var result = SavedReportViews.Remove(
                        preferences.SavedViews,
                        id,
                        SavedReportViewTags.BalanceSheet);
                    removed = result.Removed;
                    updatedAll = result.Updated;
                    return removed
                        ? preferences with { SavedViews = result.Updated }
                        : preferences;
                });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "The saved view could not be deleted: " + exception.Message;
            return false;
        }

        if (removed)
        {
            RefreshSavedViews(updatedAll);
            ViewFeedbackText = string.IsNullOrWhiteSpace(removedName)
                ? "Deleted saved view."
                : $"Deleted view \"{removedName}\".";
        }

        return removed;
    }

    public async Task<bool> ApplySavedViewAsync(SavedReportView view)
    {
        if (!SavedReportViews.CanApply(view, SavedReportViewTags.BalanceSheet))
        {
            ErrorText = "That saved view does not belong to Balance Sheet.";
            return false;
        }

        var session = _shell.Session;
        if (session is null || !_ready)
        {
            return false;
        }

        var asOf = SavedReportViews.IsAsOfValid(view.AsOf)
            ? view.AsOf!.Value
            : DateOnly.FromDateTime(DateTime.Now);

        _suppressReload = true;
        _suppressOptionWrites = true;
        try
        {
            AsOf = new DateTimeOffset(asOf.Year, asOf.Month, asOf.Day, 0, 0, 0, TimeSpan.Zero);
            HideZeroRows = view.HideZeroRows;
            ShowCommonSize = view.ShowCommonSize;
            SortIndex = (int)ReportFormatting.SortModeFromIndex(view.SortIndex);
        }
        finally
        {
            _suppressOptionWrites = false;
            _suppressReload = false;
        }

        IsExportEnabled = false;
        ViewFeedbackText = string.Empty;
        string? preferenceError = null;

        try
        {
            await _preferences.UpdateAsync(
                session.Path,
                preferences => preferences with
                {
                    BalanceSheetAsOf = asOf,
                    BalanceSheetHideZeroRows = HideZeroRows,
                    BalanceSheetShowCommonSize = ShowCommonSize,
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

    private async Task ApplyAsOfAsync()
    {
        var session = _shell.Session;
        if (session is null || !_ready)
        {
            return;
        }

        IsExportEnabled = false;

        var asOf = DateOnly.FromDateTime(AsOf.Date);
        await _preferences.UpdateAsync(
            session.Path,
            preferences => preferences with
            {
                BalanceSheetAsOf = asOf,
            });
        await ReloadAsync();
    }

    /// <summary>
    /// Steps the balance-sheet as-of date by whole calendar months, clamping
    /// month-end dates to the target month's last day, and persists the new
    /// BalanceSheetAsOf.
    /// </summary>
    public Task StepAsOfAsync(int months) =>
        SetAsOfAsync(DatePresets.ShiftMonths(DateOnly.FromDateTime(AsOf.Date), months));

    /// <summary>Sets the as-of date and persists BalanceSheetAsOf.</summary>
    public async Task SetAsOfAsync(DateOnly date)
    {
        if (!_ready || _shell.Session is null)
        {
            return;
        }

        var current = DateOnly.FromDateTime(AsOf.Date);
        if (date == current)
        {
            return;
        }

        _suppressReload = true;
        try
        {
            AsOf = new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, TimeSpan.Zero);
        }
        finally
        {
            _suppressReload = false;
        }

        await ApplyAsOfAsync();
    }

    /// <summary>Quick preset: today's as-of date.</summary>
    public Task GoToTodayAsync() =>
        SetAsOfAsync(DateOnly.FromDateTime(DateTime.Now));

    /// <summary>Quick preset: last day of the previous calendar month.</summary>
    public Task GoToEndOfLastMonthAsync() =>
        SetAsOfAsync(DatePresets.EndOfPreviousMonth(DateOnly.FromDateTime(DateTime.Now)));

    /// <summary>Quick preset: last day of the previous fiscal year (book setting).</summary>
    public Task GoToLastFiscalYearEndAsync() =>
        SetAsOfAsync(DatePresets.EndOfPreviousFiscalYear(
            DateOnly.FromDateTime(DateTime.Now),
            _shell.Session?.Settings.FiscalYearStartMonth ?? 1));

    private async Task<bool> ReloadAsync()
    {
        var generation = ++_reloadGeneration;
        var session = _shell.Session!;
        ErrorText = string.Empty;
        IsExportEnabled = false;

        var asOf = DateOnly.FromDateTime(AsOf.Date);
        BalanceSheetReport report;
        try
        {
            report = await new BalanceSheetService().BuildAsync(session, asOf);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (generation == _reloadGeneration)
            {
                ErrorText = "The balance sheet could not be built: " + exception.Message;
            }

            return false;
        }

        if (generation != _reloadGeneration)
        {
            return false;
        }

        _report = report;
        RebuildTree(session);
        UpdateTotals(session.Settings);
        UpdateStatusText(asOf);
        IsExportEnabled = generation == _reloadGeneration;
        TreeRowsChanged?.Invoke();
        return true;
    }

    private void RebuildTree(BookSession session)
    {
        var tree = FinancialStatementTreeBuilder.BuildBalanceSheet(
            _report.Rows,
            session.Settings,
            _expanded,
            CultureInfo.CurrentCulture,
            DisplayOptions,
            _report.Totals.AssetsMinor);
        Roots = tree.Roots;
        RowAccounts = tree.AccountIds;
        RowActions = BuildRowActions(_report.Rows, tree);
        UpdateEmptyState();
        OnPropertyChanged(nameof(OptionsSummaryText));
    }

    private void UpdateEmptyState()
    {
        var noMatches = Roots is not { Count: > 0 } && !string.IsNullOrWhiteSpace(FindText);
        EmptyStateText = noMatches ? $"No rows match \"{FindText.Trim()}\"." : string.Empty;
        EmptyStateVisibility = noMatches ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HandleFindChanged()
    {
        if (!_ready || _shell.Session is null)
        {
            return;
        }

        var session = _shell.Session;
        RebuildTree(session);
        UpdateStatusText(DateOnly.FromDateTime(AsOf.Date));
        TreeRowsChanged?.Invoke();
    }

    private void UpdateStatusText(DateOnly asOf)
    {
        var shown = CountRows(Roots);
        var total = _report.Rows.Count;
        var findActive = !string.IsNullOrWhiteSpace(FindText);
        var countText = shown == total && !findActive
            ? $"{total} row{(total == 1 ? string.Empty : "s")}"
            : $"{shown} of {total} rows";
        StatusText = $"As of {asOf.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)} " +
            $"\u00b7 {countText} \u00b7 {OptionsSummaryText}";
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
        if (_suppressOptionWrites || !_ready || _shell.Session is null)
        {
            return;
        }

        var session = _shell.Session;
        RebuildTree(session);
        UpdateTotals(session.Settings);
        UpdateStatusText(DateOnly.FromDateTime(AsOf.Date));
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
                    BalanceSheetHideZeroRows = HideZeroRows,
                    BalanceSheetShowCommonSize = ShowCommonSize,
                });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "The balance sheet options could not be saved: " + exception.Message;
        }
    }

    private void UpdateTotals(BookSettings settings)
    {
        var totals = _report.Totals;
        AssetsTotalsText = TotalText(totals.AssetsMinor, settings);
        LiabilitiesTotalsText = TotalText(totals.LiabilitiesMinor, settings);
        EquityTotalsText = TotalText(totals.EquityMinor, settings);
        AssetsCommonSizeText = ReportFormatting.Percent(
            ReportShaping.CommonSizePercent(totals.AssetsMinor, totals.AssetsMinor));
        LiabilitiesCommonSizeText = ReportFormatting.Percent(
            ReportShaping.CommonSizePercent(totals.LiabilitiesMinor, totals.AssetsMinor));
        EquityCommonSizeText = ReportFormatting.Percent(
            ReportShaping.CommonSizePercent(totals.EquityMinor, totals.AssetsMinor));

        IsBalanced = totals.IsBalanced;
        BalanceBadgeText = totals.IsBalanced ? "Balanced" : "Out of balance";
        BalancedBadgeVisibility = totals.IsBalanced ? Visibility.Visible : Visibility.Collapsed;
        UnbalancedBadgeVisibility = totals.IsBalanced ? Visibility.Collapsed : Visibility.Visible;
        OnPropertyChanged(nameof(IsBalanced));
    }

    private static string TotalText(long amount, BookSettings settings) =>
        amount == 0 ? "\u2014" : ReportFormatting.Amount(amount, settings);

    private static Dictionary<TreeTableRow, BalanceSheetRowAction> BuildRowActions(
        IReadOnlyList<BalanceSheetRow> reportRows,
        StatementTree tree)
    {
        var rowsById = new Dictionary<Guid, BalanceSheetRow>();
        foreach (var reportRow in reportRows)
        {
            rowsById[reportRow.AccountId] = reportRow;
        }

        var actions = new Dictionary<TreeTableRow, BalanceSheetRowAction>();
        foreach (var (treeRow, accountId) in tree.AccountIds)
        {
            if (rowsById.TryGetValue(accountId, out var reportRow))
            {
                actions[treeRow] = BalanceSheetRowClassifier.Classify(reportRow);
            }
        }

        return actions;
    }

    /// <summary>Returns the drill-down action for a tree row, if it is known.</summary>
    public bool TryGetRowAction(TreeTableRow row, out BalanceSheetRowAction action) =>
        RowActions.TryGetValue(row, out action);

    /// <summary>
    /// The tree table invokes this when the user expands or collapses a section
    /// or group row; the new state is persisted per book.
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
    /// Applies a bulk expand/collapse-all gesture to the persisted section and
    /// group set, so reloading the balance sheet restores the same detail.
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
                    BalanceSheetExpandedAccounts = [.. _expanded],
                });
        }
    }

    /// <summary>Exports the report as CSV through the shared file picker.</summary>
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
            var asOf = DateOnly.FromDateTime(AsOf.Date);
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, $"As of {asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
            var suggested = $"balance-sheet-{asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportAsync(
                suggested,
                [
                    new ReportExportFormat(
                        "CSV files",
                        ".csv",
                        new CsvBalanceSheetRenderer().Render(_report, context)),
                ]);
        }
        catch (Exception exception)
        {
            ErrorText = "The balance sheet could not be exported: " + exception.Message;
        }
    }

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
            var asOf = DateOnly.FromDateTime(AsOf.Date);
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, $"As of {asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
            var document = ReportDocumentBuilder.ForBalanceSheet(_report, context);
            var bytes = new XlsxReportRenderer().Render(document);
            var suggested = $"balance-sheet-{asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportBytesAsync(suggested, ".xlsx", "Excel files", bytes);
        }
        catch (Exception exception)
        {
            ErrorText = "The balance sheet could not be exported: " + exception.Message;
        }
    }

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
            var asOf = DateOnly.FromDateTime(AsOf.Date);
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, $"As of {asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
            var document = ReportDocumentBuilder.ForBalanceSheet(_report, context);
            var bytes = new PdfReportRenderer().Render(document);
            var suggested = $"balance-sheet-{asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportBytesAsync(suggested, ".pdf", "PDF files", bytes);
        }
        catch (Exception exception)
        {
            ErrorText = "The balance sheet could not be exported: " + exception.Message;
        }
    }
}
