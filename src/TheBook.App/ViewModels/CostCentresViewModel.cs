using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core.CostCentres;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One cost centre row in the masters list, with display markers.</summary>
public sealed record CostCentreListRow(
    CostCentreInfo Centre,
    string CategoryName,
    int Depth,
    string CodeText,
    string KindText,
    string ActiveText,
    string DescriptionText)
{
    /// <summary>Left indent for hierarchy depth.</summary>
    public Thickness IndentMargin => new(Depth * 18, 0, 0, 0);

    public override string ToString() => Centre.Name;
}

/// <summary>
/// Cost-centre masters: categories and the centres inside them. Rows are
/// never hard-deleted — deactivation flips IsActive, and reactivation goes
/// through the same update path. When the book's Cost Centres feature (F11)
/// is off the page stays reachable read-only with an enable prompt: existing
/// masters and history are preserved, only editing/allocation entry hides.
/// </summary>
public partial class CostCentresViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private int _generation;
    private bool _loaded;

    public CostCentresViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
        _shell.FeaturesChanged += OnFeaturesChanged;
    }

    public ObservableCollection<CostCategoryInfo> Categories { get; } = [];

    public ObservableCollection<CostCentreListRow> Centres { get; } = [];

    /// <summary>Group centres in the selected category that may parent a new/edited centre.</summary>
    public ObservableCollection<CostCentreInfo> ParentOptions { get; } = [];

    /// <summary>True when the F11 Cost Centres feature is on for this book.</summary>
    public bool IsCostCentresEnabled => _shell.CostCentresEnabled;

    public bool HasBook => _shell.Session is not null;

    /// <summary>Editing is available only with a book open and the feature on.</summary>
    public bool CanEdit => HasBook && IsCostCentresEnabled && !IsLoading;

    /// <summary>Visible only while the feature is off (read-only masters + F11 prompt).</summary>
    public Visibility DisabledBannerVisibility =>
        HasBook && !IsCostCentresEnabled ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial CostCategoryInfo? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial CostCentreInfo? SelectedCentre { get; set; }

    /// <summary>The selected list row; mirrors into <see cref="SelectedCentre"/>.</summary>
    [ObservableProperty]
    public partial CostCentreListRow? SelectedCentreRow { get; set; }

    partial void OnSelectedCentreRowChanged(CostCentreListRow? value) =>
        SelectedCentre = value?.Centre;

    // Category editor fields
    [ObservableProperty]
    public partial string NewCategoryName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CategoryNameEdit { get; set; } = string.Empty;

    // Centre editor fields
    [ObservableProperty]
    public partial string CentreName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CentreCode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CentreDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CentreIsGroup { get; set; }

    [ObservableProperty]
    public partial bool CentreIsActive { get; set; } = true;

    [ObservableProperty]
    public partial CostCentreInfo? SelectedParent { get; set; }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(CanEdit));

    partial void OnSelectedCategoryChanged(CostCategoryInfo? value)
    {
        CategoryNameEdit = value?.Name ?? string.Empty;
        RefreshParentOptions();
        if (value is not null)
        {
            // Creating a centre defaults to the selected category.
            LoadCentreEditor(null);
        }
    }

    partial void OnSelectedCentreChanged(CostCentreInfo? value)
    {
        if (value is not null)
        {
            LoadCentreEditor(value);
        }
    }

    private void OnFeaturesChanged()
    {
        OnPropertyChanged(nameof(IsCostCentresEnabled));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(DisabledBannerVisibility));
        if (_loaded)
        {
            _ = LoadAsync();
        }
    }

    /// <summary>Loads categories and centres; seeds the primary category when enabled.</summary>
    public async Task LoadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            Categories.Clear();
            Centres.Clear();
            StatusText = "Open a book to manage its cost centres.";
            OnPropertyChanged(nameof(HasBook));
            OnPropertyChanged(nameof(CanEdit));
            return;
        }

        var generation = ++_generation;
        _loaded = true;
        IsLoading = true;
        try
        {
            // Refresh the cached flag so this page agrees with F11.
            try
            {
                _shell.ApplyFeatures(await new BookFeaturesRepository(session).GetAsync());
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                // Keep the shell-cached flags.
            }

            var repository = new CostCentreRepository(session);
            if (_shell.CostCentresEnabled)
            {
                await repository.EnsurePrimaryCategoryAsync();
            }

            var categories = await repository.GetCategoriesAsync();
            var centres = await repository.GetCentresAsync();
            if (generation != _generation)
            {
                return;
            }

            Categories.Clear();
            foreach (var category in categories)
            {
                Categories.Add(category);
            }

            var categoryNames = categories.ToDictionary(c => c.Id, c => c.Name);
            var byId = centres.ToDictionary(c => c.Id);

            Centres.Clear();
            foreach (var centre in centres)
            {
                var depth = DepthOf(centre, byId);
                Centres.Add(new CostCentreListRow(
                    centre,
                    categoryNames.GetValueOrDefault(centre.CategoryId, string.Empty),
                    depth,
                    string.IsNullOrWhiteSpace(centre.Code) ? "—" : centre.Code,
                    centre.IsGroup ? "Group" : "Leaf",
                    centre.IsActive ? "Active" : "Inactive",
                    centre.Description ?? string.Empty));
            }

            if (SelectedCentreRow is not null)
            {
                SelectedCentreRow = Centres.FirstOrDefault(row => row.Centre.Id == SelectedCentreRow.Centre.Id);
            }

            if (SelectedCategory is null || Categories.All(c => c.Id != SelectedCategory.Id))
            {
                SelectedCategory = Categories.FirstOrDefault();
            }
            else
            {
                SelectedCategory = Categories.First(c => c.Id == SelectedCategory.Id);
                CategoryNameEdit = SelectedCategory.Name;
            }

            RefreshParentOptions();
            StatusText = IsCostCentresEnabled
                ? $"{Categories.Count} categor{(Categories.Count == 1 ? "y" : "ies")} · {Centres.Count} cost centre(s)."
                : "Cost Centres is off for this book (F11). Masters below are read-only; posted allocations stay visible on vouchers.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            if (generation == _generation)
            {
                StatusText = "Cost centres could not be loaded: " + exception.Message;
            }
        }
        finally
        {
            if (generation == _generation)
            {
                IsLoading = false;
            }

            OnPropertyChanged(nameof(IsCostCentresEnabled));
            OnPropertyChanged(nameof(CanEdit));
            OnPropertyChanged(nameof(DisabledBannerVisibility));
            OnPropertyChanged(nameof(HasBook));
        }
    }

    private static int DepthOf(CostCentreInfo centre, Dictionary<Guid, CostCentreInfo> byId)
    {
        var depth = 0;
        var seen = new HashSet<Guid> { centre.Id };
        var current = centre;
        while (current.ParentId is Guid parentId && byId.TryGetValue(parentId, out var parent) && seen.Add(parentId))
        {
            depth++;
            current = parent;
        }

        return depth;
    }

    private void RefreshParentOptions()
    {
        ParentOptions.Clear();
        var categoryId = SelectedCentre?.CategoryId ?? SelectedCategory?.Id;
        if (categoryId is not { } id)
        {
            return;
        }

        foreach (var row in Centres)
        {
            var centre = row.Centre;
            if (centre.CategoryId == id && centre.IsGroup && centre.Id != SelectedCentre?.Id)
            {
                ParentOptions.Add(centre);
            }
        }
    }

    private void LoadCentreEditor(CostCentreInfo? centre)
    {
        CentreName = centre?.Name ?? string.Empty;
        CentreCode = centre?.Code ?? string.Empty;
        CentreDescription = centre?.Description ?? string.Empty;
        CentreIsGroup = centre?.IsGroup ?? false;
        CentreIsActive = centre?.IsActive ?? true;
        SelectedParent = centre?.ParentId is Guid parentId
            ? ParentOptions.FirstOrDefault(option => option.Id == parentId)
            : null;
    }

    /// <summary>Creates a category named in the editor.</summary>
    [RelayCommand]
    private async Task CreateCategoryAsync()
    {
        if (!CanEdit || _shell.Session is not { } session)
        {
            return;
        }

        var result = await new CostCentreRepository(session).InsertCategoryAsync(
            new CostCategoryInfo(Guid.NewGuid(), NewCategoryName.Trim()));
        if (!result.Success)
        {
            StatusText = string.Join(" ", result.Errors);
            return;
        }

        NewCategoryName = string.Empty;
        await LoadAsync();
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == result.Value!.Id);
        StatusText = $"Category “{result.Value!.Name}” created.";
    }

    /// <summary>Renames (and may reactivate) the selected category.</summary>
    [RelayCommand]
    private async Task SaveCategoryAsync()
    {
        if (!CanEdit || _shell.Session is not { } session || SelectedCategory is not { } category)
        {
            StatusText = "Select a category first.";
            return;
        }

        var result = await new CostCentreRepository(session).UpdateCategoryAsync(
            category with { Name = CategoryNameEdit.Trim() });
        if (!result.Success)
        {
            StatusText = string.Join(" ", result.Errors);
            return;
        }

        await LoadAsync();
        StatusText = $"Category “{result.Value!.Name}” saved.";
    }

    /// <summary>Deactivates the selected category (history is preserved).</summary>
    [RelayCommand]
    private async Task DeactivateCategoryAsync()
    {
        if (!CanEdit || _shell.Session is not { } session || SelectedCategory is not { } category)
        {
            StatusText = "Select a category first.";
            return;
        }

        await new CostCentreRepository(session).DeactivateCategoryAsync(category.Id);
        await LoadAsync();
        StatusText = $"Category “{category.Name}” deactivated. Existing centres and allocations are preserved.";
    }

    /// <summary>
    /// Creates the centre described by the editor in the selected category, or
    /// saves it over the selected centre when one is selected. IsActive is
    /// carried through the update, so ticking "Active" reactivates an
    /// inactive centre.
    /// </summary>
    [RelayCommand]
    private async Task SaveCentreAsync()
    {
        if (!CanEdit || _shell.Session is not { } session)
        {
            return;
        }

        var repository = new CostCentreRepository(session);
        var categoryId = SelectedCentre?.CategoryId ?? SelectedCategory?.Id;
        if (categoryId is not { } resolvedCategoryId)
        {
            StatusText = "Select a category first.";
            return;
        }

        var centre = new CostCentreInfo(
            SelectedCentre?.Id ?? Guid.NewGuid(),
            resolvedCategoryId,
            SelectedParent?.Id,
            CentreName.Trim(),
            string.IsNullOrWhiteSpace(CentreCode) ? null : CentreCode.Trim(),
            CentreIsGroup,
            CentreIsActive,
            SelectedCentre?.SortOrder ?? 0,
            string.IsNullOrWhiteSpace(CentreDescription) ? null : CentreDescription.Trim());

        var result = SelectedCentre is null
            ? await repository.InsertCentreAsync(centre)
            : await repository.UpdateCentreAsync(centre);
        if (!result.Success)
        {
            StatusText = string.Join(" ", result.Errors);
            return;
        }

        await LoadAsync();
        SelectedCentreRow = Centres.FirstOrDefault(row => row.Centre.Id == result.Value!.Id);
        StatusText = $"Cost centre “{result.Value!.Name}” saved.";
    }

    /// <summary>Starts a new centre in the selected category (clears the selection).</summary>
    [RelayCommand]
    private void NewCentre()
    {
        SelectedCentreRow = null;
        SelectedCentre = null;
        RefreshParentOptions();
        LoadCentreEditor(null);
    }

    /// <summary>Deactivates the selected centre (history is preserved).</summary>
    [RelayCommand]
    private async Task DeactivateCentreAsync()
    {
        if (!CanEdit || _shell.Session is not { } session || SelectedCentre is not { } centre)
        {
            StatusText = "Select a cost centre first.";
            return;
        }

        await new CostCentreRepository(session).DeactivateCentreAsync(centre.Id);
        await LoadAsync();
        StatusText = $"Cost centre “{centre.Name}” deactivated. Posted allocations stay on their vouchers.";
    }
}
