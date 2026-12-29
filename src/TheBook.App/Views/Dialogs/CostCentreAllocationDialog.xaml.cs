using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook.Core.CostCentres;
using TheBook.Data;
using TheBook_App.ViewModels;

namespace TheBook_App.Views.Dialogs;

/// <summary>One cost centre offered by the allocation dialog, grouped by category.</summary>
public sealed record CostCentreChoice(CostCentreInfo Centre, string DisplayLabel)
{
    public override string ToString() => DisplayLabel;
}

/// <summary>One editable split row in the allocation dialog.</summary>
public sealed partial class CostAllocationEditRow : ObservableObject
{
    public CostAllocationEditRow(IReadOnlyList<CostCentreChoice> options)
    {
        Options = options;
    }

    [ObservableProperty]
    public partial IReadOnlyList<CostCentreChoice> Options { get; set; }

    [ObservableProperty]
    public partial CostCentreChoice? SelectedCentre { get; set; }

    [ObservableProperty]
    public partial string AmountInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PercentInput { get; set; } = string.Empty;
}

/// <summary>
/// Splits one journal line across active leaf cost centres. Amounts are
/// entered as positive magnitudes and signed from the line's Dr/Cr side, then
/// checked with <see cref="CostCentreAllocationValidator"/> before Apply is
/// allowed — the same rules posting enforces. Esc cancels via the standard
/// ContentDialog close button.
/// </summary>
public sealed partial class CostCentreAllocationDialog : ContentDialog
{
    private readonly BookSettings _settings;
    private readonly long _lineAmountMinor; // positive magnitude
    private readonly bool _isDebit;
    private readonly IReadOnlyDictionary<Guid, CostCentreRef> _refs;
    private readonly IReadOnlyList<CostCentreChoice> _allOptions;
    private readonly ObservableCollection<CostAllocationEditRow> _rows = [];
    private bool _applying;

    private CostCentreAllocationDialog(
        BookSettings settings,
        bool isDebit,
        long lineAmountMinor,
        string lineLabel,
        IReadOnlyList<CostCentreInfo> centres,
        IReadOnlyList<CostCategoryInfo> categories,
        IReadOnlyList<CostCentreAllocationInput> existing)
    {
        InitializeComponent();
        _settings = settings;
        _isDebit = isDebit;
        _lineAmountMinor = lineAmountMinor;
        var categoryNames = categories.ToDictionary(category => category.Id, category => category.Name);
        var activeCategoryIds = categories
            .Where(category => category.IsActive)
            .Select(category => category.Id)
            .ToHashSet();
        _refs = centres.ToDictionary(
            centre => centre.Id,
            centre => new CostCentreRef(
                centre.Id,
                centre.IsActive && activeCategoryIds.Contains(centre.CategoryId),
                centre.IsGroup,
                centre.Name));
        _allOptions = centres
            .Where(centre => centre.IsActive && activeCategoryIds.Contains(centre.CategoryId) && !centre.IsGroup)
            .OrderBy(centre => categoryNames.GetValueOrDefault(centre.CategoryId, string.Empty), StringComparer.OrdinalIgnoreCase)
            .ThenBy(centre => centre.SortOrder)
            .ThenBy(centre => centre.Name, StringComparer.OrdinalIgnoreCase)
            .Select(centre => new CostCentreChoice(
                centre,
                $"{categoryNames.GetValueOrDefault(centre.CategoryId, "Cost centre")} — {centre.Name}" +
                (string.IsNullOrWhiteSpace(centre.Code) ? string.Empty : $" ({centre.Code})")))
            .ToList();

        LineText.Text = $"{lineLabel} · {Format(lineAmountMinor)} {(isDebit ? "Dr" : "Cr")}";
        RowsList.ItemsSource = _rows;
        NoCentresText.Visibility = _allOptions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var allocation in existing)
        {
            var option = _allOptions.FirstOrDefault(candidate => candidate.Centre.Id == allocation.CostCentreId);
            var row = NewRow();
            row.SelectedCentre = option;
            row.AmountInput = Format(Math.Abs(allocation.AmountMinor));
            _rows.Add(row);
        }

        if (_rows.Count == 0 && _allOptions.Count > 0)
        {
            _rows.Add(NewRow());
        }

        foreach (var row in _rows)
        {
            row.PropertyChanged += OnRowChanged;
        }

        PrimaryButtonClick += OnPrimaryButtonClick;
        Opened += (_, _) => RefreshValidation();
        RefreshValidation();
    }

    /// <summary>The signed allocations chosen in the dialog, set only on a valid Apply.</summary>
    public IReadOnlyList<CostCentreAllocationInput>? ResultAllocations { get; private set; }

    /// <summary>Labels (centre id → display name) for the chosen centres.</summary>
    public IReadOnlyDictionary<Guid, string> ResultLabels { get; private set; } = new Dictionary<Guid, string>();

    /// <summary>
    /// Shows the dialog and returns the signed splits to store (with labels
    /// for the journal chip), an empty list when the user cleared them, or
    /// null allocations when cancelled.
    /// </summary>
    public static async Task<(IReadOnlyList<CostCentreAllocationInput>? Allocations, IReadOnlyDictionary<Guid, string> Labels)> ShowAsync(
        XamlRoot xamlRoot,
        BookSession session,
        bool isDebit,
        long lineAmountMinor,
        string lineLabel,
        IReadOnlyList<CostCentreAllocationInput> existing)
    {
        ArgumentNullException.ThrowIfNull(xamlRoot);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(existing);

        var repository = new CostCentreRepository(session);
        var centres = await repository.GetCentresAsync();
        var categories = await repository.GetCategoriesAsync();

        var dialog = new CostCentreAllocationDialog(
            session.Settings, isDebit, lineAmountMinor, lineLabel, centres, categories, existing)
        {
            XamlRoot = xamlRoot,
        };
        await dialog.ShowAsync();
        return (dialog.ResultAllocations, dialog.ResultLabels);
    }

    private CostAllocationEditRow NewRow() => new(FilteredOptions(SearchBox?.Text));

    private IReadOnlyList<CostCentreChoice> FilteredOptions(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return _allOptions;
        }

        var term = search.Trim();
        return _allOptions
            .Where(option => option.DisplayLabel.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs args)
    {
        if (SearchBox is null || _rows.Count == 0)
        {
            return;
        }

        var filtered = FilteredOptions(SearchBox.Text);
        for (var index = 0; index < _rows.Count; index++)
        {
            // Update the row's options in place instead of mutating the
            // ObservableCollection while it is being enumerated, and keep any
            // centre already selected on this row even if the filter hides it.
            var row = _rows[index];
            IReadOnlyList<CostCentreChoice> options = filtered;
            if (row.SelectedCentre is { } selected && !filtered.Contains(selected))
            {
                options = filtered.Append(selected).ToList();
            }

            row.Options = options;
        }

        RefreshValidation();
    }

    private void OnAddRowClick(object sender, RoutedEventArgs args)
    {
        var row = NewRow();
        row.PropertyChanged += OnRowChanged;
        _rows.Add(row);
        RefreshValidation();
    }

    private void OnRemoveRowClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is CostAllocationEditRow row)
        {
            row.PropertyChanged -= OnRowChanged;
            _rows.Remove(row);
            RefreshValidation();
        }
    }

    private void OnPercentClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not CostAllocationEditRow row)
        {
            return;
        }

        if (!decimal.TryParse(row.PercentInput.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var percent) ||
            percent <= 0 || percent > 100)
        {
            ShowErrors(["Enter a percentage between 0 and 100 for this split."]);
            return;
        }

        var minor = (long)Math.Round(_lineAmountMinor * (decimal)percent / 100m, MidpointRounding.AwayFromZero);
        row.AmountInput = Format(minor);
    }

    private void OnClearClick(object sender, RoutedEventArgs args)
    {
        foreach (var row in _rows)
        {
            row.SelectedCentre = null;
            row.AmountInput = string.Empty;
            row.PercentInput = string.Empty;
        }

        _rows.Clear();
        RefreshValidation();
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        RefreshValidation();

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_applying)
        {
            return;
        }

        if (!TryBuildSigned(out var signed, out var errors))
        {
            args.Cancel = true;
            ShowErrors(errors);
            return;
        }

        _applying = true;
        ResultAllocations = signed;
        ResultLabels = signed.ToDictionary(
            allocation => allocation.CostCentreId,
            allocation => _allOptions.FirstOrDefault(option => option.Centre.Id == allocation.CostCentreId)?.DisplayLabel
                ?? allocation.CostCentreId.ToString());
    }

    private bool TryBuildSigned(out IReadOnlyList<CostCentreAllocationInput> signed, out List<string> errors)
    {
        signed = [];
        errors = [];
        if (_rows.Count == 0)
        {
            return true; // cleared allocations
        }

        var sign = _isDebit ? -1L : 1L;
        var inputs = new List<CostCentreAllocationInput>();
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.SelectedCentre is null)
            {
                errors.Add($"Split {i + 1}: choose a cost centre, or remove the row.");
                continue;
            }

            if (!AmountExpression.TryEvaluateMinor(row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var minor) || minor <= 0)
            {
                errors.Add($"Split {i + 1}: enter a positive amount.");
                continue;
            }

            inputs.Add(new CostCentreAllocationInput(row.SelectedCentre.Centre.Id, sign * minor));
        }

        if (errors.Count > 0)
        {
            return false;
        }

        var signedLine = _isDebit ? -_lineAmountMinor : _lineAmountMinor;
        var validation = CostCentreAllocationValidator.Validate(signedLine, inputs, _refs);
        if (!validation.IsValid)
        {
            errors.AddRange(validation.Errors.Select(Prettify));
            return false;
        }

        signed = inputs;
        return true;
    }

    private void RefreshValidation()
    {
        if (!IsLoaded && _rows.Count == 0 && LineText is null)
        {
            return;
        }

        long allocated = 0;
        foreach (var row in _rows)
        {
            if (AmountExpression.TryEvaluateMinor(row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var minor) && minor > 0)
            {
                allocated += minor;
            }
        }

        AllocatedText.Text = Format(allocated);
        RemainingText.Text = Format(_lineAmountMinor - allocated);
        RemainingText.Foreground = allocated == _lineAmountMinor
            ? (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.InkBrush"]
            : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.DangerBrush"];

        if (TryBuildSigned(out _, out var errors))
        {
            ErrorText.Visibility = Visibility.Collapsed;
            IsPrimaryButtonEnabled = _allOptions.Count > 0 || _rows.Count == 0;
        }
        else
        {
            // Keep Apply clickable-looking but reported: ContentDialog has no
            // live disable feedback worth hiding errors behind; block on click.
            if (errors.Count > 0 && _rows.Count > 0)
            {
                ShowErrors(errors);
            }
        }
    }

    private string Prettify(string error) => error
        .Replace("Allocation", "Split", StringComparison.Ordinal);

    private void ShowErrors(IReadOnlyList<string> errors)
    {
        ErrorText.Text = string.Join("\n", errors);
        ErrorText.Visibility = Visibility.Visible;
    }

    private string Format(long minor) =>
        new Money(minor, _settings.DecimalPlaces, _settings.Currency).Format(CultureInfo.CurrentCulture);
}
