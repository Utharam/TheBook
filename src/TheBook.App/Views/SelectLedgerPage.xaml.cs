using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The Select Ledger list from the Familiar Gateway (D→A→L), rendered in
/// Utharam surfaces: typing filters the posting accounts, arrow keys move
/// through them, Enter opens the highlighted account's statement, and Esc
/// returns to the Gateway (the shell owns the final fallback).
/// </summary>
public sealed partial class SelectLedgerPage : Page, IFocusLanding, IShortcutHints
{
    private readonly SelectLedgerViewModel _viewModel;
    private readonly ShellViewModel _shell;

    public SelectLedgerPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = AppHost.Services.GetRequiredService<SelectLedgerViewModel>();
        DataContext = _viewModel;
    }

    public string ShortcutHints =>
        "Type Filter    ↓ List    Enter Open statement    Esc Back to Gateway";

    public void FocusOnEntered(NavigationMode mode) => FocusSearch();

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = LoadAndFocusAsync();
    }

    private async Task LoadAndFocusAsync()
    {
        await _viewModel.LoadAsync();
        FocusSearch();
    }

    private void FocusSearch() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            SearchBox.SelectAll();
        });

    private void FocusList()
    {
        var item = _viewModel.SelectedItem ?? _viewModel.CurrentItem;
        if (item is null)
        {
            return;
        }

        AccountsList.SelectedItem = item;
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            AccountsList.UpdateLayout();
            AccountsList.ScrollIntoView(item);
            AccountsList.UpdateLayout();
            if (AccountsList.ContainerFromItem(item) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                AccountsList.Focus(FocusState.Keyboard);
            }
        });
    }

    /// <summary>Opens the highlighted account's statement on the Ledger page.</summary>
    private void OpenCurrent()
    {
        var item = _viewModel.CurrentItem;
        if (item is null)
        {
            return;
        }

        Frame.Navigate(
            typeof(LedgerPage),
            new LedgerNavigationRequest(item.Account.Id, Source: "Select ledger"));
    }

    private void OnSearchPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                e.Handled = true;
                OpenCurrent();
                break;
            case VirtualKey.Down:
                if (_viewModel.Items.Count > 0)
                {
                    e.Handled = true;
                    if (_viewModel.SelectedItem is null)
                    {
                        _viewModel.MoveSelection(1);
                    }

                    FocusList();
                }

                break;
            case VirtualKey.Escape when !string.IsNullOrWhiteSpace(_viewModel.SearchText):
                _viewModel.SearchText = string.Empty;
                e.Handled = true;
                break;
        }
    }

    private void OnListPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                e.Handled = true;
                OpenCurrent();
                break;
            case VirtualKey.Down:
                if (_viewModel.Items.Count > 0)
                {
                    e.Handled = true;
                    _viewModel.MoveSelection(1);
                    FocusList();
                }

                break;
            case VirtualKey.Up:
                if (_viewModel.Items.Count > 0)
                {
                    e.Handled = true;
                    _viewModel.MoveSelection(-1);
                    FocusList();
                }

                break;
        }

        // Esc is left unhandled so the shell returns to the Gateway.
    }

    private void OnListDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => OpenCurrent();

    private void OnOpenClick(object sender, RoutedEventArgs args) => OpenCurrent();

    private void OnBackClick(object sender, RoutedEventArgs args)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
        else
        {
            _shell.RequestNavigation("Gateway");
        }
    }
}
