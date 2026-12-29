using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// On-demand review scan page. Findings are grouped by kind; A records an
/// attestation, D dismisses, Enter opens the account's ledger (guarded while
/// a text field has focus). Esc is left to the shell.
/// </summary>
public sealed partial class ReviewScanPage : Page, IFocusLanding, IShortcutHints
{
    private readonly ReviewScanViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private readonly ObservableCollection<ReviewFindingGroup> _groups = [];
    private bool _loaded;

    public ReviewScanPage()
    {
        InitializeComponent();

        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = AppHost.Services.GetRequiredService<ReviewScanViewModel>();
        DataContext = _viewModel;
        _viewModel.AttestRequested += OnAttestRequested;
        _viewModel.Findings.CollectionChanged += OnFindingsChanged;

        var grouped = new CollectionViewSource
        {
            IsSourceGrouped = true,
            ItemsPath = new PropertyPath("Items"),
            Source = _groups,
        };
        FindingsList.ItemsSource = grouped.View;
        Loaded += (_, _) => _loaded = true;
    }

    public string ShortcutHints =>
        "A Attest    D Dismiss    Enter Open ledger    Esc Back";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            RunScanButton.Focus(FocusState.Keyboard);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = LoadAndFocusAsync();
    }

    private async Task LoadAndFocusAsync()
    {
        await _viewModel.LoadAsync();
        RunScanButton.Focus(FocusState.Keyboard);
    }

    private void OnFindingsChanged(object? sender, NotifyCollectionChangedEventArgs args) =>
        RebuildGroups();

    private void RebuildGroups()
    {
        _groups.Clear();
        foreach (var group in _viewModel.Findings.GroupBy(row => row.KindLabel))
        {
            _groups.Add(new ReviewFindingGroup(group.Key, group.ToList()));
        }
    }

    private async Task<TheBook.Core.Audit.AuditNote?> OnAttestRequested(ReviewFindingRow row)
    {
        if (XamlRoot is null || _shell.Session is null)
        {
            return null;
        }

        return await AuditNoteDialog.ShowAsync(
            XamlRoot,
            _shell.Session,
            row.Finding.RelevantDate ?? _viewModel.AsOf,
            row.Finding.AccountId,
            reason: row.Finding.SuggestedReason,
            narrativePlaceholder: row.Finding.Explanation);
    }

    private async void OnAttestClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is ReviewFindingRow row)
        {
            await _viewModel.AttestAsync(row);
        }
    }

    private async void OnDismissClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is ReviewFindingRow row)
        {
            await _viewModel.DismissAsync(row);
        }
    }

    private async void OnUndoClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is ReviewFindingRow row)
        {
            await _viewModel.UndoDismissAsync(row);
        }
    }

    private void OnOpenAccount(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is ReviewFindingRow row)
        {
            _shell.RequestLedger(row.Finding.AccountId);
        }
    }

    private void OnAdjustThresholdsClick(object sender, RoutedEventArgs args)
    {
        ThresholdExpander.IsExpanded = true;
        DormancyBox.Focus(FocusState.Keyboard);
        DormancyBox.SelectAll();
    }

    private void OnPagePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (IsTextInputFocused() ||
            FindingsList.SelectedItem is not ReviewFindingRow row)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.A:
                e.Handled = true;
                _ = _viewModel.AttestAsync(row);
                break;
            case VirtualKey.D:
                e.Handled = true;
                _ = row.IsResolved
                    ? _viewModel.UndoDismissAsync(row)
                    : _viewModel.DismissAsync(row);
                break;
            case VirtualKey.Enter:
                e.Handled = true;
                _shell.RequestLedger(row.Finding.AccountId);
                break;
        }
    }

    private bool IsTextInputFocused()
    {
        if (XamlRoot is null)
        {
            return false;
        }

        var focused = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        while (focused is not null)
        {
            if (focused is TextBox or AutoSuggestBox or SmartDateBox)
            {
                return true;
            }

            focused = VisualTreeHelper.GetParent(focused);
        }

        return false;
    }
}

/// <summary>One kind group for the grouped findings list.</summary>
public sealed class ReviewFindingGroup(string key, List<ReviewFindingRow> items) : List<ReviewFindingRow>(items)
{
    public string Key { get; } = key;

    public IReadOnlyList<ReviewFindingRow> Items => this;
}
