using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;

namespace TheBook_App.ViewModels;

/// <summary>
/// Shared state for the report screens: the date-window presets, the custom
/// window, and the per-book preference persistence. Screens derive from this
/// and add their own filters and data.
/// </summary>
public abstract partial class ReportViewModelBase : ObservableObject
{
    protected ReportViewModelBase(ShellViewModel shell, ReportPreferencesStore preferences)
    {
        _shell = shell;
        _preferences = preferences;
    }

    protected readonly ShellViewModel _shell;
    protected readonly ReportPreferencesStore _preferences;

    /// <summary>Set while preferences or code update the state, so saves are not triggered by the update itself.</summary>
    protected bool _suppressPreferenceWrites;

    /// <summary>
    /// False until the first load applied the saved preferences. Controls can
    /// deliver spurious Changed signals while the page initializes; they must
    /// not snapshot the pre-load state into the preference file.
    /// </summary>
    protected bool Ready { get; private set; }

    protected void MarkReady() => Ready = true;

    private int _reloadGeneration;

    /// <summary>Starts a reload and invalidates any older in-flight reload.</summary>
    protected int BeginReload() => ++_reloadGeneration;

    /// <summary>True when this reload is still the newest one.</summary>
    protected bool IsLatestReload(int generation) => generation == _reloadGeneration;

    public IReadOnlyList<string> PresetLabels { get; } =
    [
        "Today", "This Week", "This Month", "This FY", "All Time", "Custom",
    ];

    [ObservableProperty]
    public partial int PresetIndex { get; set; }

    [ObservableProperty]
    public partial DateOnly StartDate { get; set; }

    [ObservableProperty]
    public partial DateOnly EndDate { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    /// <summary>Hides the error slot entirely when there is nothing to show.</summary>
    public Visibility ErrorTextVisibility =>
        string.IsNullOrWhiteSpace(ErrorText) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnErrorTextChanged(string value) =>
        OnPropertyChanged(nameof(ErrorTextVisibility));

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ViewFeedbackText { get; set; } = string.Empty;

    public Visibility ViewFeedbackVisibility =>
        string.IsNullOrWhiteSpace(ViewFeedbackText) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnViewFeedbackTextChanged(string value) =>
        OnPropertyChanged(nameof(ViewFeedbackVisibility));

    /// <summary>Raised when the saved-views list for this report changes.</summary>
    public event Action? SavedViewsChanged;

    /// <summary>Saved views belonging to this report, ordered by name.</summary>
    public IReadOnlyList<SavedViewItem> SavedViews { get; private set; } = [];

    /// <summary>Total saved views across all reports in the current book (for the 50-view cap).</summary>
    public int TotalSavedViewCount { get; private set; }

    public bool IsSavedViewsAtCapacity =>
        TotalSavedViewCount >= SavedReportViews.MaxViewsPerBook;

    public IReadOnlyList<string> SavedViewNames =>
        SavedViews.Select(item => item.Name).ToList();

    protected void RefreshSavedViews(IReadOnlyList<SavedReportView>? allViews, string reportTag)
    {
        var nonNull = (allViews ?? []).Where(v => v is not null).ToList();
        TotalSavedViewCount = nonNull.Count;
        SavedViews = SavedReportViews.ForReport(nonNull, reportTag)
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

    protected async Task<bool> PersistSavedViewAsync(SavedReportView candidate)
    {
        var session = _shell.Session;
        if (session is null || !Ready)
        {
            return false;
        }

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
        RefreshSavedViews(updatedAll, candidate.ReportTag);
        ViewFeedbackText = outcome.Overwritten
            ? $"Updated view \"{outcome.Saved.Name}\"."
            : $"Saved view \"{outcome.Saved.Name}\".";
        return true;
    }

    protected async Task<bool> DeleteSavedViewAsync(Guid id, string reportTag)
    {
        var session = _shell.Session;
        if (session is null || !Ready)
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
                            string.Equals(v.ReportTag, reportTag, StringComparison.Ordinal))
                        ?.Name;
                    var result = SavedReportViews.Remove(preferences.SavedViews, id, reportTag);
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
            RefreshSavedViews(updatedAll, reportTag);
            ViewFeedbackText = string.IsNullOrWhiteSpace(removedName)
                ? "Deleted saved view."
                : $"Deleted view \"{removedName}\".";
        }

        return removed;
    }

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

    partial void OnFindTextChanged(string value) => OnFindStateChanged();

    partial void OnSortIndexChanged(int value)
    {
        OnPropertyChanged(nameof(SortMode));
        if (!_suppressPreferenceWrites)
        {
            OnFindStateChanged();
        }
    }

    /// <summary>Rebuilds the displayed tree when the session find/sort changes.</summary>
    protected virtual void OnFindStateChanged()
    {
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

    public bool HasBook => _shell.Session is not null;

    partial void OnPresetIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CustomPickersVisibility));

        if (_suppressPreferenceWrites)
        {
            return;
        }

        if ((DatePreset)value != DatePreset.Custom)
        {
            // Recompute the resolved window; the flag keeps the two date
            // writes from firing the change hook separately.
            _suppressDateReload = true;
            try
            {
                var (start, end) = ResolvePreset(value);
                StartDate = start;
                EndDate = end;
            }
            finally
            {
                _suppressDateReload = false;
            }
        }
        else if (IsUnset(StartDate) && IsUnset(EndDate))
        {
            // First visit to Custom with no saved window: start from today.
            _suppressDateReload = true;
            try
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                StartDate = today;
                EndDate = today;
            }
            finally
            {
                _suppressDateReload = false;
            }
        }

        RequestFilterReload();
    }

    /// <summary>Set while the code recomputes the window, so the date hooks stay quiet.</summary>
    protected bool _suppressDateReload;

    partial void OnStartDateChanged(DateOnly value)
    {
        if (_suppressPreferenceWrites || _suppressDateReload)
        {
            return;
        }

        RequestFilterReload();
    }

    partial void OnEndDateChanged(DateOnly value)
    {
        if (_suppressPreferenceWrites || _suppressDateReload)
        {
            return;
        }

        RequestFilterReload();
    }

    /// <summary>
    /// Called once per user-driven window or filter change. Derived screens
    /// reload their data here; the call always sees the final bound state.
    /// </summary>
    protected abstract void OnFilterChanged();

    protected void RequestFilterReload()
    {
        if (!Ready || _shell.Session is null)
        {
            return;
        }

        OnFilterChanged();
    }

    /// <summary>The From/To pickers only apply to the Custom preset.</summary>
    public Visibility CustomPickersVisibility =>
        (DatePreset)PresetIndex == DatePreset.Custom ? Visibility.Visible : Visibility.Collapsed;

    protected BookSettings? Settings => _shell.Session?.Settings;

    /// <summary>The inclusive window the report should use.</summary>
    protected (DateOnly Start, DateOnly End) ResolveWindow() =>
        (DatePreset)PresetIndex == DatePreset.Custom
            ? (StartDate, EndDate)
            : ResolvePreset(PresetIndex);

    /// <summary>
    /// Steps the active report window by <paramref name="delta"/> preset-sized
    /// units and transitions stepped presets to Custom so the stepped window is
    /// persisted in the existing per-report CustomStart/CustomEnd fields. All
    /// Time is a no-op. Returns true when the window changed.
    /// </summary>
    public bool StepPeriod(int delta)
    {
        if (!Ready || _shell.Session is null || delta == 0)
        {
            return false;
        }

        var preset = (DatePreset)PresetIndex;
        if (preset == DatePreset.AllTime)
        {
            return false;
        }

        var (start, end) = ResolveWindow();
        var (nextStart, nextEnd) = DatePresets.Step(
            preset,
            start,
            end,
            delta,
            Settings?.FiscalYearStartMonth ?? 1);
        if (nextStart == start && nextEnd == end)
        {
            return false;
        }

        if (preset == DatePreset.Custom)
        {
            _suppressDateReload = true;
            try
            {
                StartDate = nextStart;
                EndDate = nextEnd;
            }
            finally
            {
                _suppressDateReload = false;
            }
        }
        else
        {
            // Hold preference writes while both the preset and the stepped dates
            // move together, then reload once so ApplyWindowAsync persists the
            // final Custom window.
            _suppressPreferenceWrites = true;
            try
            {
                PresetIndex = (int)DatePreset.Custom;
                StartDate = nextStart;
                EndDate = nextEnd;
            }
            finally
            {
                _suppressPreferenceWrites = false;
            }
        }

        RequestFilterReload();
        return true;
    }

    protected (DateOnly Start, DateOnly End) ResolvePreset(int index) =>
        DatePresets.Resolve(
            (DatePreset)index,
            DateOnly.FromDateTime(DateTime.Now),
            Settings?.FiscalYearStartMonth ?? 1);

    /// <summary>Applies the book's saved preferences to the state without triggering saves.</summary>
    protected async Task<ReportPreferences> LoadPreferencesAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return ReportPreferences.Default;
        }

        var preferences = await _preferences.LoadAsync(session.Path);
        _suppressPreferenceWrites = true;
        try
        {
            PresetIndex = SectionPreset(preferences);
            if ((DatePreset)PresetIndex == DatePreset.Custom)
            {
                // A stored year-0001 window means "nothing sensible saved";
                // start the pickers from today instead.
                var today = DateOnly.FromDateTime(DateTime.Now);
                StartDate = SectionCustomStart(preferences) is { } start && !IsUnset(start) ? start : today;
                EndDate = SectionCustomEnd(preferences) is { } end && !IsUnset(end) ? end : today;
            }
        }
        finally
        {
            _suppressPreferenceWrites = false;
        }

        return preferences;
    }

    protected static bool IsUnset(DateOnly value) =>
        value == default || value == DateOnly.MinValue || value == DateOnly.MaxValue;

    protected abstract int SectionPreset(ReportPreferences preferences);

    protected abstract DateOnly? SectionCustomStart(ReportPreferences preferences);

    protected abstract DateOnly? SectionCustomEnd(ReportPreferences preferences);
}
