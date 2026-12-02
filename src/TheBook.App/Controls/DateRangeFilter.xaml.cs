using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;

namespace TheBook_App.Controls;

/// <summary>
/// Report date-window filter: preset combo plus From/To pickers for the
/// Custom preset. The three properties are dependency properties bound to the
/// page's view model; user edits are written back through the bindings and
/// the view model reloads from its own property changes, so control events
/// never race the bound state.
/// </summary>
public sealed partial class DateRangeFilter : UserControl
{
    public static readonly DependencyProperty PresetIndexProperty =
        DependencyProperty.Register(
            nameof(PresetIndex),
            typeof(int),
            typeof(DateRangeFilter),
            new PropertyMetadata(0, OnPresetIndexChanged));

    public static readonly DependencyProperty StartDateProperty =
        DependencyProperty.Register(
            nameof(StartDate),
            typeof(DateOnly),
            typeof(DateRangeFilter),
            new PropertyMetadata(default(DateOnly), OnStartDateChanged));

    public static readonly DependencyProperty EndDateProperty =
        DependencyProperty.Register(
            nameof(EndDate),
            typeof(DateOnly),
            typeof(DateRangeFilter),
            new PropertyMetadata(default(DateOnly), OnEndDateChanged));

    private bool _syncing;

    public DateRangeFilter()
    {
        InitializeComponent();
        PresetBox.ItemsSource = new[]
        {
            "Today", "This Week", "This Month", "This FY", "All Time", "Custom",
        };
        Loaded += (_, _) => SyncVisuals();
    }

    public int PresetIndex
    {
        get => (int)GetValue(PresetIndexProperty);
        set => SetValue(PresetIndexProperty, value);
    }

    public DateOnly StartDate
    {
        get => (DateOnly)GetValue(StartDateProperty);
        set => SetValue(StartDateProperty, value);
    }

    public DateOnly EndDate
    {
        get => (DateOnly)GetValue(EndDateProperty);
        set => SetValue(EndDateProperty, value);
    }

    private static void OnPresetIndexChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((DateRangeFilter)sender).SyncVisuals();

    private void SyncVisuals()
    {
        _syncing = true;
        try
        {
            PresetBox.SelectedIndex = PresetIndex;
            var custom = (DatePreset)PresetIndex == DatePreset.Custom;
            FromBox.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            ToBox.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static void OnStartDateChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((DateRangeFilter)sender).SyncPicker(((DateRangeFilter)sender).FromBox, ((DateRangeFilter)sender).StartDate);

    private static void OnEndDateChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((DateRangeFilter)sender).SyncPicker(((DateRangeFilter)sender).ToBox, ((DateRangeFilter)sender).EndDate);

    // DatePicker.Date is a DateTimeOffset; keep the picker and the DateOnly
    // property in step without re-entering the user-change handlers.
    private void SyncPicker(DatePicker picker, DateOnly value)
    {
        _syncing = true;
        try
        {
            picker.Date = new DateTimeOffset(value.Year, value.Month, value.Day, 0, 0, 0, TimeSpan.Zero);
        }
        finally
        {
            _syncing = false;
        }
    }

    // User edits write back through the dependency properties; the view model
    // reloads from its own property changes. Programmatic syncs are guarded,
    // and transient empty selections are ignored so a late event delivery
    // cannot write a stale value over the bound state.
    private void OnPresetSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_syncing || PresetBox.SelectedIndex < 0)
        {
            return;
        }

        PresetIndex = PresetBox.SelectedIndex;
    }

    private void OnFromChanged(object sender, DatePickerValueChangedEventArgs args)
    {
        if (_syncing)
        {
            return;
        }

        StartDate = DateOnly.FromDateTime(FromBox.Date.Date);
    }

    private void OnToChanged(object sender, DatePickerValueChangedEventArgs args)
    {
        if (_syncing)
        {
            return;
        }

        EndDate = DateOnly.FromDateTime(ToBox.Date.Date);
    }
}
