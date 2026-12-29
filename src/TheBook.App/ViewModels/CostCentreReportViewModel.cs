using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Core.CostCentres;
using TheBook.Data;
using TheBook.Reports;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>Category filter option ("All categories" carries a null id).</summary>
public sealed record CostCentreCategoryOption(string Label, Guid? CategoryId)
{
    public override string ToString() => Label;
}

/// <summary>One flattened display row inside a category section.</summary>
public sealed record CostCentreReportRow(
    string IndentText,
    string Name,
    string CodeText,
    string DebitText,
    string CreditText,
    string NetText,
    bool IsGroup,
    bool IsUnallocated)
{
    public Thickness IndentMargin => new(NameDepth * 18, 0, 0, 0);

    public int NameDepth { get; init; }
}

/// <summary>One category section with its tie-out line.</summary>
public sealed record CostCentreCategorySection(
    string CategoryName,
    bool IsActive,
    IReadOnlyList<CostCentreReportRow> Rows,
    string AllocatedText,
    string UnallocatedText,
    string TotalText,
    string TieOutText);

/// <summary>
/// Cost Centre Summary: allocated / unallocated / total per category from
/// <see cref="CostCentreReportService"/>. Defaults to the current fiscal year
/// through today. When the F11 Cost Centres feature is off, the page explains
/// itself instead of building (posted allocations are untouched history).
/// </summary>
public partial class CostCentreReportViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private int _generation;
    private bool _ready;
    private CostCentreSummary? _summary;
    private (DateOnly From, DateOnly To) _window;

    public CostCentreReportViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
        _shell.FeaturesChanged += OnFeaturesChanged;
    }

    public ObservableCollection<CostCentreCategoryOption> CategoryOptions { get; } = [];

    public ObservableCollection<CostCentreCategorySection> Sections { get; } = [];

    public bool HasBook => _shell.Session is not null;

    public bool IsCostCentresEnabled => _shell.CostCentresEnabled;

    /// <summary>Visible while the feature is off (explains, links to F11).</summary>
    public Visibility DisabledVisibility =>
        HasBook && !IsCostCentresEnabled ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ContentVisibility =>
        HasBook && IsCostCentresEnabled ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EmptyVisibility => !HasBook ? Visibility.Visible : Visibility.Collapsed;

    public Visibility NoDataVisibility =>
        HasBook && IsCostCentresEnabled && !IsLoading && Sections.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    public bool IsRefreshEnabled => HasBook && IsCostCentresEnabled && !IsLoading;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Period start (date only matters; bound to a SmartDateBox).</summary>
    [ObservableProperty]
    public partial DateTimeOffset FromDate { get; set; } = DateTimeOffset.Now;

    /// <summary>Period end, inclusive.</summary>
    [ObservableProperty]
    public partial DateTimeOffset ToDate { get; set; } = DateTimeOffset.Now;

    [ObservableProperty]
    public partial CostCentreCategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial bool HideZero { get; set; }

    public Visibility ErrorTextVisibility =>
        string.IsNullOrWhiteSpace(ErrorText) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility StatusTextVisibility =>
        string.IsNullOrWhiteSpace(StatusText) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(ErrorTextVisibility));

    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(StatusTextVisibility));

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsRefreshEnabled));
        OnPropertyChanged(nameof(NoDataVisibility));
    }

    partial void OnFromDateChanged(DateTimeOffset value) => RequestReload();

    partial void OnToDateChanged(DateTimeOffset value) => RequestReload();

    partial void OnSelectedCategoryChanged(CostCentreCategoryOption? value) => RequestReload();

    partial void OnHideZeroChanged(bool value) => RequestReload();

    private void OnFeaturesChanged()
    {
        OnPropertyChanged(nameof(IsCostCentresEnabled));
        OnPropertyChanged(nameof(DisabledVisibility));
        OnPropertyChanged(nameof(ContentVisibility));
        OnPropertyChanged(nameof(IsRefreshEnabled));
        OnPropertyChanged(nameof(NoDataVisibility));
        if (_ready)
        {
            _ = ReloadAsync();
        }
    }

    private void RequestReload()
    {
        if (_ready)
        {
            _ = ReloadAsync();
        }
    }

    /// <summary>First load: defaults the window to this fiscal year through today.</summary>
    public async Task LoadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            Sections.Clear();
            NotifyState();
            return;
        }

        // Default window: fiscal-year start through today.
        var today = DateOnly.FromDateTime(DateTime.Now);
        try
        {
            FromDate = ToOffset(FiscalYear.Range(today, session.Settings.FiscalYearStartMonth).Start);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or InvalidOperationException)
        {
            FromDate = ToOffset(session.Settings.BooksStartDate);
        }

        ToDate = ToOffset(today);
        _ready = true;
        NotifyState();
        await ReloadAsync();
    }

    /// <summary>Rebuilds the summary for the current filters.</summary>
    [RelayCommand]
    private Task RefreshAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            NotifyState();
            return;
        }

        if (!_shell.CostCentresEnabled)
        {
            Sections.Clear();
            _summary = null;
            StatusText = string.Empty;
            NotifyState();
            return;
        }

        var generation = ++_generation;
        var from = DateOnly.FromDateTime(FromDate.Date);
        var to = DateOnly.FromDateTime(ToDate.Date);
        _window = (from, to);
        IsLoading = true;
        ErrorText = string.Empty;
        StatusText = "Loading cost centre summary…";

        try
        {
            var repository = new CostCentreRepository(session);
            var categories = await repository.GetCategoriesAsync(
                includeInactive: true,
                cancellationToken: default);
            if (generation != _generation)
            {
                return;
            }

            PopulateCategoryOptions(categories);

            var filter = new CostCentreSummaryFilter(
                From: from,
                To: to,
                CategoryId: SelectedCategory?.CategoryId,
                HideZeroRows: HideZero);
            var summary = await new CostCentreReportService().BuildAsync(session, from, to, filter);
            if (generation != _generation)
            {
                return;
            }

            if (to < from)
            {
                ErrorText = "The period end date cannot be before the start date.";
                Sections.Clear();
                _summary = null;
                StatusText = string.Empty;
                return;
            }

            _summary = summary;
            Sections.Clear();
            foreach (var category in summary.Categories)
            {
                Sections.Add(ToSection(category, session.Settings));
            }

            StatusText =
                $"{summary.LineCount} line(s) · {summary.AllocationCount} allocation(s) · " +
                $"{from.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)} to {to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or ArgumentException)
        {
            if (generation == _generation)
            {
                ErrorText = "The cost centre summary could not be built: " + exception.Message;
                StatusText = string.Empty;
            }
        }
        finally
        {
            if (generation == _generation)
            {
                IsLoading = false;
            }

            NotifyState();
        }
    }

    private void PopulateCategoryOptions(IReadOnlyList<CostCategoryInfo> categories)
    {
        var selectedId = SelectedCategory?.CategoryId;
        CategoryOptions.Clear();
        CategoryOptions.Add(new CostCentreCategoryOption("All categories", null));
        foreach (var category in categories)
        {
            CategoryOptions.Add(new CostCentreCategoryOption(category.Name, category.Id));
        }

        SelectedCategory = CategoryOptions.FirstOrDefault(option => option.CategoryId == selectedId)
            ?? CategoryOptions[0];
    }

    private static CostCentreCategorySection ToSection(CostCentreCategorySummary category, BookSettings settings)
    {
        var rows = new List<CostCentreReportRow>();
        foreach (var row in category.Rows)
        {
            rows.Add(new CostCentreReportRow(
                string.Empty,
                row.Name + (row.IsGroup ? "  (group)" : string.Empty) + (row.IsActive ? string.Empty : "  (inactive)"),
                row.Code ?? string.Empty,
                row.DebitMinor == 0 ? "—" : ReportFormatting.Amount(row.DebitMinor, settings),
                row.CreditMinor == 0 ? "—" : ReportFormatting.Amount(row.CreditMinor, settings),
                ReportFormatting.Balance(row.NetSignedMinor, settings),
                row.IsGroup,
                row.IsUnallocated)
            {
                NameDepth = row.Level,
            });
        }

        return new CostCentreCategorySection(
            category.CategoryName,
            category.IsActive,
            rows,
            ReportFormatting.Balance(category.AllocatedTotalMinor, settings),
            ReportFormatting.Balance(category.UnallocatedMinor, settings),
            ReportFormatting.Balance(category.TotalMinor, settings),
            $"Allocated {ReportFormatting.Balance(category.AllocatedTotalMinor, settings)} + " +
            $"Unallocated {ReportFormatting.Balance(category.UnallocatedMinor, settings)} = " +
            $"Total {ReportFormatting.Balance(category.TotalMinor, settings)}");
    }

    /// <summary>Builds the CSV export (Ctrl+E) for the loaded summary.</summary>
    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (_summary is null || _shell.Session is null)
        {
            return;
        }

        var settings = _shell.Session.Settings;
        var builder = new StringBuilder();
        builder.AppendLine("Category,Cost Centre,Code,Debit,Credit,Net,Group,Unallocated,Active");
        foreach (var category in _summary.Categories)
        {
            foreach (var row in category.Rows)
            {
                builder
                    .Append(Csv(category.CategoryName)).Append(',')
                    .Append(Csv(row.Name)).Append(',')
                    .Append(Csv(row.Code ?? string.Empty)).Append(',')
                    .Append(ReportFormatting.Amount(row.DebitMinor, settings)).Append(',')
                    .Append(ReportFormatting.Amount(row.CreditMinor, settings)).Append(',')
                    .Append(Csv(ReportFormatting.Balance(row.NetSignedMinor, settings))).Append(',')
                    .Append(row.IsGroup ? "yes" : "no").Append(',')
                    .Append(row.IsUnallocated ? "yes" : "no").Append(',')
                    .Append(row.IsActive ? "yes" : "no")
                    .AppendLine();
            }
        }

        builder.AppendLine();
        foreach (var category in _summary.Categories)
        {
            builder.AppendLine(
                $"{Csv(category.CategoryName)} tie-out,Allocated {ReportFormatting.Balance(category.AllocatedTotalMinor, settings)}," +
                $"Unallocated {ReportFormatting.Balance(category.UnallocatedMinor, settings)}," +
                $"Total {ReportFormatting.Balance(category.TotalMinor, settings)}");
        }

        await ReportExport.ExportAsync(
            $"cost-centre-summary-{_window.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
            $"-to-{_window.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            [new ReportExportFormat("CSV files", ".csv", builder.ToString())]);
    }

    private static string Csv(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;

    private void NotifyState()
    {
        OnPropertyChanged(nameof(HasBook));
        OnPropertyChanged(nameof(IsCostCentresEnabled));
        OnPropertyChanged(nameof(DisabledVisibility));
        OnPropertyChanged(nameof(ContentVisibility));
        OnPropertyChanged(nameof(EmptyVisibility));
        OnPropertyChanged(nameof(NoDataVisibility));
        OnPropertyChanged(nameof(IsRefreshEnabled));
    }

    private static DateTimeOffset ToOffset(DateOnly date) => new(
        date.Year, date.Month, date.Day, 0, 0, 0, DateTimeOffset.Now.Offset);
}
