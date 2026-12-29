using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;
using Windows.UI.Core;

namespace TheBook_App.Views;

/// <summary>
/// Tree editor for the chart of accounts. The single content frame owns this
/// page; the account shortcut routes through the shell to the same opening
/// balances editor as every other entry point.
/// Keyboard: Ctrl+F filters, Insert/Ctrl+N adds an account, Ctrl+Shift+N adds a
/// group, Enter/F2 edits, Delete deactivates, Ctrl+O opens opening balances.
/// </summary>
public sealed partial class ChartOfAccountsPage : Page, IFocusLanding, IShortcutHints
{
    private readonly ChartOfAccountsViewModel _viewModel;
    private bool _loaded;
    private bool _openAddLedger;
    private bool _alterLedger;

    public ChartOfAccountsPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<ChartOfAccountsViewModel>();
        DataContext = _viewModel;
    }

    public string ShortcutHints =>
        "Ctrl+F Filter    Insert / Ctrl+N Account    Ctrl+Shift+N Group    Enter / F2 Edit    Delete Deactivate    Ctrl+O Opening balance";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (_viewModel.FilterText.Length > 0)
                {
                    FilterBox.Focus(FocusState.Keyboard);
                }
                else
                {
                    AccountTree.Focus(FocusState.Keyboard);
                }
            });
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _openAddLedger = e.Parameter is string tag &&
            string.Equals(tag, "new-ledger", StringComparison.OrdinalIgnoreCase);
        _alterLedger = e.Parameter is string alterTag &&
            string.Equals(alterTag, "alter-ledger", StringComparison.OrdinalIgnoreCase);
        _viewModel.EditRequested -= OnEditRequested;
        _viewModel.EditRequested += OnEditRequested;
        _ = LoadAndFocusAsync();
    }

    private async Task LoadAndFocusAsync()
    {
        await _viewModel.LoadAsync();
        _loaded = true;
        if (_openAddLedger)
        {
            _openAddLedger = false;
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                _ = _viewModel.AddAccountCommand.ExecuteAsync(null));
            return;
        }

        if (_alterLedger)
        {
            _alterLedger = false;
            _viewModel.StatusText = "Choose or filter an account, then press Enter or F2 to alter it.";
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                FilterBox.Focus(FocusState.Keyboard);
                FilterBox.SelectAll();
            });
            return;
        }

        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            AccountTree.Focus(FocusState.Keyboard));
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        _viewModel.EditRequested -= OnEditRequested;
        base.OnNavigatedFrom(e);
    }

    private async Task<AccountDraft?> OnEditRequested(AccountDraft draft)
    {
        var dialog = new AccountEditorDialog(draft, _viewModel.Accounts, _viewModel.Validate)
        {
            XamlRoot = XamlRoot,
        };
        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? dialog.Draft : null;
    }

    private void OnSelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args) =>
        _viewModel.SelectedAccount = args.AddedItems.FirstOrDefault() as AccountNode;

    private void OnAccountSearchSelectionChanged(object sender, SelectionChangedEventArgs args) =>
        _viewModel.SelectedAccount = args.AddedItems.FirstOrDefault() as AccountNode;

    private void OnFilterPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && _viewModel.FilterText.Length > 0)
        {
            _viewModel.FilterText = string.Empty;
            FilterBox.Text = string.Empty;
            e.Handled = true;
            return;
        }

        if (e.Key is not (VirtualKey.Down or VirtualKey.Enter) || _viewModel.FilterMatches.Count == 0)
        {
            return;
        }

        e.Handled = true;
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (AccountSearchList.SelectedIndex < 0)
            {
                AccountSearchList.SelectedIndex = 0;
            }

            AccountSearchList.UpdateLayout();
            if (AccountSearchList.ContainerFromIndex(AccountSearchList.SelectedIndex) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                AccountSearchList.Focus(FocusState.Keyboard);
            }
        });
    }

    private void OnFindAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        FilterBox.Focus(FocusState.Keyboard);
        FilterBox.SelectAll();
    }

    private void OnTreePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var control = IsDown(VirtualKey.Control);
        var shift = IsDown(VirtualKey.Shift);
        if (control && e.Key == VirtualKey.N)
        {
            e.Handled = true;
            if (shift)
            {
                _ = _viewModel.AddGroupCommand.ExecuteAsync(_viewModel.SelectedAccount);
            }
            else
            {
                _ = _viewModel.AddAccountCommand.ExecuteAsync(_viewModel.SelectedAccount);
            }

            return;
        }

        if (control && e.Key == VirtualKey.O)
        {
            e.Handled = true;
            _viewModel.SetOpeningBalanceCommand.Execute(_viewModel.SelectedAccount);
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Insert:
                e.Handled = true;
                _ = _viewModel.AddAccountCommand.ExecuteAsync(_viewModel.SelectedAccount);
                break;
            case VirtualKey.Enter:
            case VirtualKey.F2:
                e.Handled = true;
                _ = _viewModel.EditCommand.ExecuteAsync(_viewModel.SelectedAccount);
                break;
            case VirtualKey.Delete:
                e.Handled = true;
                _ = _viewModel.DeactivateCommand.ExecuteAsync(_viewModel.SelectedAccount);
                break;
        }
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == VirtualKey.Escape &&
            ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), FilterBox) &&
            _viewModel.FilterText.Length > 0)
        {
            _viewModel.FilterText = string.Empty;
            FilterBox.Text = string.Empty;
            e.Handled = true;
        }
    }

    private static bool IsDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) ==
        CoreVirtualKeyStates.Down;

    private void OnRowContextRequested(object sender, ContextRequestedEventArgs args)
    {
        if (NodeFrom(sender) is { } node)
        {
            _viewModel.SelectedAccount = node;
        }
    }

    private void OnAddChildGroup(object sender, RoutedEventArgs args) =>
        _ = _viewModel.AddGroupCommand.ExecuteAsync(NodeFrom(sender));

    private void OnAddChildAccount(object sender, RoutedEventArgs args) =>
        _ = _viewModel.AddAccountCommand.ExecuteAsync(NodeFrom(sender));

    private void OnEdit(object sender, RoutedEventArgs args) =>
        _ = _viewModel.EditCommand.ExecuteAsync(NodeFrom(sender));

    private void OnDeactivate(object sender, RoutedEventArgs args) =>
        _ = _viewModel.DeactivateCommand.ExecuteAsync(NodeFrom(sender));

    private void OnSetOpeningBalance(object sender, RoutedEventArgs args) =>
        _viewModel.SetOpeningBalanceCommand.Execute(NodeFrom(sender));

    private AccountNode? NodeFrom(object sender) =>
        (sender as FrameworkElement)?.DataContext as AccountNode ?? _viewModel.SelectedAccount;
}
