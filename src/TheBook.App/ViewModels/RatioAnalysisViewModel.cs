using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;

namespace TheBook_App.ViewModels;

/// <summary>
/// Ratio analysis: totals-based ratios for the chosen period plus
/// classification-dependent ratios when the chart exposes Tally-style groups.
/// Unavailable ratios are listed separately with a plain reason instead of
/// showing meaningless zeroes.
/// </summary>
public partial class RatioAnalysisViewModel : ReportViewModelBase
{
    private readonly RatioAnalysisService _service;
    private bool _loaded;

    public RatioAnalysisViewModel(
        ShellViewModel shell,
        ReportPreferencesStore preferences,
        RatioAnalysisService service)
        : base(shell, preferences)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    /// <summary>Computed ratio cards in display order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RatioItem> AvailableItems { get; set; } = [];

    /// <summary>Unavailable ratio cards with reasons, in display order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RatioItem> UnavailableItems { get; set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial Visibility EmptyVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility ContentVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility AvailableListVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility NoAvailableVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility UnavailableVisibility { get; set; } = Visibility.Collapsed;

    public bool IsRefreshEnabled => HasBook && !IsLoading;

    /// <summary>Hides the status line entirely while there is nothing to say.</summary>
    public Visibility StatusTextVisibility =>
        string.IsNullOrWhiteSpace(StatusText) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// Ratios default to the current fiscal year through today. The preference
    /// record has no ratio section yet, so changing the period here never
    /// overwrites another report screen's saved window.
    /// </summary>
    protected override int SectionPreset(ReportPreferences preferences) => (int)DatePreset.ThisFiscalYear;

    protected override DateOnly? SectionCustomStart(ReportPreferences preferences) => null;

    protected override DateOnly? SectionCustomEnd(ReportPreferences preferences) => null;

    protected override void OnFilterChanged() => _ = ReloadAsync();

    partial void OnAvailableItemsChanged(IReadOnlyList<RatioItem> value) => UpdateVisibility();

    partial void OnUnavailableItemsChanged(IReadOnlyList<RatioItem> value) => UpdateVisibility();

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsRefreshEnabled));
        UpdateVisibility();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(StatusText))
        {
            OnPropertyChanged(nameof(StatusTextVisibility));
        }
    }

    /// <summary>Loads the ratio report for the open book, or shows the empty state without one.</summary>
    public async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        if (_shell.Session is null)
        {
            AvailableItems = [];
            UnavailableItems = [];
            ErrorText = string.Empty;
            StatusText = string.Empty;
            IsLoading = false;
            UpdateVisibility();
            return;
        }

        await LoadPreferencesAsync();
        _loaded = true;
        MarkReady();
        UpdateVisibility();
        await ReloadAsync();
    }

    /// <summary>Rebuilds the ratio cards for the current period.</summary>
    [RelayCommand]
    private Task RefreshAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            UpdateVisibility();
            return;
        }

        var generation = BeginReload();
        IsLoading = true;
        ErrorText = string.Empty;
        StatusText = "Loading ratios\u2026";

        var (start, end) = ResolveWindow();
        RatioAnalysisReport report;
        try
        {
            report = await _service.BuildAsync(session, start, end);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (IsLatestReload(generation))
            {
                ErrorText = "The ratio analysis could not be built: " + exception.Message;
                StatusText = string.Empty;
                IsLoading = false;
            }

            return;
        }

        if (!IsLatestReload(generation))
        {
            return;
        }

        AvailableItems = report.AvailableItems;
        UnavailableItems = report.UnavailableItems;
        StatusText =
            $"{report.AvailableItems.Count} available \u00b7 " +
            $"{report.UnavailableItems.Count} need more detail \u00b7 " +
            DatePresets.FormatWindow(start, end);
        IsLoading = false;
    }

    private void UpdateVisibility()
    {
        var hasBook = _shell.Session is not null;
        EmptyVisibility = hasBook ? Visibility.Collapsed : Visibility.Visible;
        ContentVisibility = hasBook ? Visibility.Visible : Visibility.Collapsed;
        AvailableListVisibility = AvailableItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoAvailableVisibility =
            hasBook && !IsLoading && AvailableItems.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        UnavailableVisibility = UnavailableItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        OnPropertyChanged(nameof(HasBook));
        OnPropertyChanged(nameof(IsRefreshEnabled));
    }
}
