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
/// The profit and loss: the revenue and expense tree over a date window, with total
/// revenue, total expenses, net profit, and CSV export.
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
    public partial bool IsExportEnabled { get; set; }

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
        await ReloadAsync();
        MarkReady();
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

    private async Task ReloadAsync()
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

            return;
        }

        if (!IsLatestReload(generation))
        {
            return;
        }

        _report = report;
        var tree = FinancialStatementTreeBuilder.BuildProfitAndLoss(
            _report.Rows,
            session.Settings,
            _expanded,
            CultureInfo.CurrentCulture);
        Roots = tree.Roots;
        RowAccounts = tree.AccountIds;

        UpdateTotals(session.Settings);
        StatusText = $"{_report.Rows.Count} row{(_report.Rows.Count == 1 ? string.Empty : "s")} · " +
            DatePresets.FormatWindow(start, end);
        IsExportEnabled = IsLatestReload(generation);
        TreeRowsChanged?.Invoke();
    }

    private void UpdateTotals(BookSettings settings)
    {
        var totals = _report.Totals;
        RevenueTotalsText = TotalText(totals.RevenueMinor, settings);
        ExpensesTotalsText = TotalText(totals.ExpensesMinor, settings);
        NetProfitTotalsText = TotalText(totals.NetProfitMinor, settings);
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
