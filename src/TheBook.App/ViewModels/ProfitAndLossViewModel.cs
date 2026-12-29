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
/// The profit and loss: the revenue and expense tree over a date window, with total
/// revenue, total expenses, net profit, per-book display options (zero-row hiding
/// and common-size percentage of revenue), and exports. Exports always contain the
/// complete report; display options shape the screen only.
/// </summary>
public partial class ProfitAndLossViewModel : ReportViewModelBase
{
    private ProfitAndLossReport _report = new([], new ProfitAndLossTotals(0, 0, 0));
    private HashSet<Guid> _expanded = [];

    public ProfitAndLossViewModel(ShellViewModel shell, ReportPreferencesStore preferences)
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
    public partial string RevenueTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string ExpensesTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string NetProfitTotalsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string RevenueCommonSizeText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string ExpensesCommonSizeText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string NetProfitCommonSizeText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial bool HideZeroRows { get; set; }

    [ObservableProperty]
    public partial bool ShowCommonSize { get; set; }

    [ObservableProperty]
    public partial bool IsExportEnabled { get; set; }

    [ObservableProperty]
    public partial string EmptyStateText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility EmptyStateVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>Readable summary of the active F12 options for the popover and status line.</summary>
    public string OptionsSummaryText =>
        $"{(HideZeroRows ? "Hiding zeros" : "All rows")} · " +
        $"{(ShowCommonSize ? "Common-size % of revenue" : "Amounts only")}";

    private ProfitAndLossDisplayOptions DisplayOptions =>
        new(
            HideZeroRows: HideZeroRows,
            ShowCommonSize: ShowCommonSize,
            FindQuery: FindText,
            SortMode: SortMode);

    partial void OnHideZeroRowsChanged(bool value) => HandleOptionChanged();

    partial void OnShowCommonSizeChanged(bool value) => HandleOptionChanged();

    protected override int SectionPreset(ReportPreferences preferences) => preferences.ProfitAndLossPreset;

    protected override DateOnly? SectionCustomStart(ReportPreferences preferences) =>
        preferences.ProfitAndLossCustomStart;

    protected override DateOnly? SectionCustomEnd(ReportPreferences preferences) =>
        preferences.ProfitAndLossCustomEnd;

    /// <summary>The report's active inclusive date window.</summary>
    public (DateOnly Start, DateOnly End) CurrentWindow => ResolveWindow();

    /// <summary>The date window changed; rebuild the report and remember.</summary>
    protected override void OnFilterChanged() => _ = ApplyWindowAsync();

    public async Task LoadAsync()
    {
        if (_shell.Session is null)
        {
            ErrorText = "Open a book to see its profit and loss.";
            Roots = null;
            TreeRowsChanged?.Invoke();
            return;
        }

        var preferences = await LoadPreferencesAsync();
        _expanded = [.. preferences.ProfitAndLossExpandedAccounts];
        _suppressPreferenceWrites = true;
        try
        {
            HideZeroRows = preferences.ProfitAndLossHideZeroRows;
            ShowCommonSize = preferences.ProfitAndLossShowCommonSize;
        }
        finally
        {
            _suppressPreferenceWrites = false;
        }

        await ReloadAsync();
        RefreshSavedViews(preferences.SavedViews, SavedReportViewTags.ProfitAndLoss);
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
            ReportTag = SavedReportViewTags.ProfitAndLoss,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            Preset = PresetIndex,
            CustomStart = isCustom ? StartDate : null,
            CustomEnd = isCustom ? EndDate : null,
            SortIndex = SortIndex,
            HideZeroRows = HideZeroRows,
            ShowCommonSize = ShowCommonSize,
        };
    }

    public Task<bool> SaveCurrentViewAsync(string name) =>
        PersistSavedViewAsync(CaptureCurrentView(name));

    public Task<bool> DeleteSavedViewAsync(Guid id) =>
        DeleteSavedViewAsync(id, SavedReportViewTags.ProfitAndLoss);

    public async Task<bool> ApplySavedViewAsync(SavedReportView view)
    {
        if (!SavedReportViews.CanApply(view, SavedReportViewTags.ProfitAndLoss))
        {
            ErrorText = "That saved view does not belong to Profit & Loss.";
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
            ShowCommonSize = view.ShowCommonSize;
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
                    ProfitAndLossPreset = (int)preset,
                    ProfitAndLossCustomStart = customStart,
                    ProfitAndLossCustomEnd = customEnd,
                    ProfitAndLossHideZeroRows = HideZeroRows,
                    ProfitAndLossShowCommonSize = ShowCommonSize,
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
                    ProfitAndLossPreset = PresetIndex,
                    ProfitAndLossCustomStart = custom ? StartDate : null,
                    ProfitAndLossCustomEnd = custom ? EndDate : null,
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
        ProfitAndLossReport report;
        try
        {
            report = await new ProfitAndLossService().BuildAsync(session, start, end);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (IsLatestReload(generation))
            {
                ErrorText = "The profit and loss could not be built: " + exception.Message;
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
        var tree = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            _report.Rows,
            session.Settings,
            _expanded,
            CultureInfo.CurrentCulture,
            DisplayOptions,
            _report.Totals.RevenueMinor);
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
        UpdateTotals(session.Settings);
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
                    ProfitAndLossHideZeroRows = HideZeroRows,
                    ProfitAndLossShowCommonSize = ShowCommonSize,
                });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "The profit and loss options could not be saved: " + exception.Message;
        }
    }

    private void UpdateTotals(BookSettings settings)
    {
        var totals = _report.Totals;
        RevenueTotalsText = TotalText(totals.RevenueMinor, settings);
        ExpensesTotalsText = TotalText(totals.ExpensesMinor, settings);
        NetProfitTotalsText = TotalText(totals.NetProfitMinor, settings);
        RevenueCommonSizeText = ReportFormatting.Percent(
            ReportShaping.CommonSizePercent(totals.RevenueMinor, totals.RevenueMinor));
        ExpensesCommonSizeText = ReportFormatting.Percent(
            ReportShaping.CommonSizePercent(totals.ExpensesMinor, totals.RevenueMinor));
        NetProfitCommonSizeText = ReportFormatting.Percent(
            ReportShaping.CommonSizePercent(totals.NetProfitMinor, totals.RevenueMinor));
    }

    private static string TotalText(long amount, BookSettings settings) =>
        amount == 0 ? "\u2014" : ReportFormatting.Amount(amount, settings);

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
                    ProfitAndLossExpandedAccounts = [.. _expanded],
                });
        }
    }

    private string PeriodText(DateOnly start, DateOnly end) =>
        DatePresets.FormatWindow(start, end);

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
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var suggested = $"profit-and-loss-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportAsync(
                suggested,
                [
                    new ReportExportFormat(
                        "CSV files",
                        ".csv",
                        new CsvProfitAndLossRenderer().Render(_report, context)),
                ]);
        }
        catch (Exception exception)
        {
            ErrorText = "The profit and loss could not be exported: " + exception.Message;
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
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var document = ReportDocumentBuilder.ForProfitAndLoss(_report, context);
            var bytes = new XlsxReportRenderer().Render(document);
            var suggested = $"profit-and-loss-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportBytesAsync(suggested, ".xlsx", "Excel files", bytes);
        }
        catch (Exception exception)
        {
            ErrorText = "The profit and loss could not be exported: " + exception.Message;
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
            var (start, end) = ResolveWindow();
            var context = new ReportRenderContext(session.Settings.Name, session.Settings, PeriodText(start, end));
            var document = ReportDocumentBuilder.ForProfitAndLoss(_report, context);
            var bytes = new PdfReportRenderer().Render(document);
            var suggested = $"profit-and-loss-{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                $"-to-{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            await ReportExport.ExportBytesAsync(suggested, ".pdf", "PDF files", bytes);
        }
        catch (Exception exception)
        {
            ErrorText = "The profit and loss could not be exported: " + exception.Message;
        }
    }
}
