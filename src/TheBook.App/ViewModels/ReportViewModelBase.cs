using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Data;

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

    private (DateOnly Start, DateOnly End) ResolvePreset(int index) =>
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

    private static bool IsUnset(DateOnly value) =>
        value == default || value == DateOnly.MinValue || value == DateOnly.MaxValue;

    protected abstract int SectionPreset(ReportPreferences preferences);

    protected abstract DateOnly? SectionCustomStart(ReportPreferences preferences);

    protected abstract DateOnly? SectionCustomEnd(ReportPreferences preferences);
}
