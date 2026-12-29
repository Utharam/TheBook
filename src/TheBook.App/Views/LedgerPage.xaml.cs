using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The ledger: the account tree on the left, the statement of the selected
/// account on the right with opening/running/closing balances. A row opens its
/// voucher; Enter on a search result or on a posting account in the tree
/// opens the account and lands on the statement so keyboard users can drill
/// in without a mouse.
/// </summary>
public sealed partial class LedgerPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private static readonly TreeTableColumn[] Columns =
    [
        new() { Header = "Date", Width = new GridLength(90) },
        new() { Header = "Type", Width = new GridLength(80) },
        new() { Header = "Number", Width = new GridLength(110) },
        new() { Header = "Narration", Width = new GridLength(1, GridUnitType.Star) },
        new() { Header = "Debit", Width = new GridLength(95), IsNumeric = true },
        new() { Header = "Credit", Width = new GridLength(95), IsNumeric = true },
        new() { Header = "Balance", Width = new GridLength(120), IsNumeric = true },
    ];

    private readonly LedgerViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _focusStatementWhenLoaded;
    private bool _landedWithRequest;
    private LedgerNavigationRequest? _pendingRequest;

    public LedgerPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<LedgerViewModel>();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        DataContext = _viewModel;
        _viewModel.AddNoteRequested += OnAddNoteRequested;

        StatementTable.Columns = Columns;
        StatementTable.RowClicked += OnStatementRowActivated;
        StatementTable.RowActivated += OnStatementRowActivated;
        _viewModel.StatementChanged += OnStatementChanged;
        _viewModel.VoucherRequested += request => Frame.Navigate(typeof(VoucherDetailPage), request);
    }

    public string ShortcutHints =>
        "Ctrl+F Search    Enter Open    Alt+2 Copy voucher    Alt+F2 Period    Ctrl+E Export CSV    Alt+N Audit note";

    /// <summary>Alt+2 shell hook: duplicate the selected ledger voucher as a Journal draft.</summary>
    public bool CopySelectedVoucher()
    {
        if (StatementTable.SelectedRow is not { } row ||
            !_viewModel.RowVouchers.TryGetValue(row, out var voucherId))
        {
            return false;
        }

        _shell.RequestManualJournal(new ManualEntryRequest(VoucherType.Journal, voucherId));
        return true;
    }

    public void FocusPeriod() => PeriodFilter.FocusPreset();

    public void FocusOnEntered(NavigationMode mode)
    {
        // Focus is chosen after the async load in LoadAndFocusAsync so a quick
        // load can never race with a late landing focus and steal the row.
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _pendingRequest = args.Parameter as LedgerNavigationRequest;
        _landedWithRequest = _pendingRequest is not null && NavigationFocus.RecallGuid("Ledger.Row") is null;
        _ = LoadAndFocusAsync(_pendingRequest);
    }

    private async Task LoadAndFocusAsync(LedgerNavigationRequest? request)
    {
        var restoringRow = NavigationFocus.RecallGuid("Ledger.Row") is not null;
        await _viewModel.LoadAsync(request);
        if (request is null && !restoringRow)
        {
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                AccountSearchBox.Focus(FocusState.Keyboard);
                AccountSearchBox.SelectAll();
            });
        }
    }

    private void OnStatementChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_viewModel.StatementRoots is { Count: > 0 } rows)
            {
                StatementTable.SetRows(rows);
            }
            else
            {
                StatementTable.SetRows([]);
            }

            if (NavigationFocus.RecallGuid("Ledger.Row") is Guid voucherId)
            {
                var row = _viewModel.RowVouchers.FirstOrDefault(pair => pair.Value == voucherId).Key;
                if (row is not null)
                {
                    NavigationFocus.Remember("Ledger.Row", null);
                    _landedWithRequest = false;
                    StatementTable.SelectAndFocus(row);
                    return;
                }
            }

            var hasRows = _viewModel.StatementRoots is { Count: > 0 };
            if (_focusStatementWhenLoaded)
            {
                _focusStatementWhenLoaded = false;
                _landedWithRequest = false;
                FocusStatementOrSearch(hasRows);
            }
            else if (_pendingRequest is not null)
            {
                _pendingRequest = null;
                _landedWithRequest = false;
                FocusStatementOrSearch(hasRows);
            }
        });

    private void FocusStatementOrSearch(bool hasRows)
    {
        if (hasRows)
        {
            StatementTable.FocusList();
        }
        else
        {
            AccountSearchBox.Focus(FocusState.Keyboard);
            AccountSearchBox.SelectAll();
        }
    }

    private void OnStatementRowActivated(TreeTableRow row)
    {
        if (_viewModel.RowNotes.TryGetValue(row, out var note))
        {
            // Note rows open the read-only detail dialog, never a voucher.
            if (XamlRoot is not null)
            {
                _ = AuditNoteDetailDialog.ShowAsync(
                    XamlRoot,
                    note,
                    _viewModel.SelectedAccountItem?.Label);
            }

            return;
        }

        if (_viewModel.RowVouchers.TryGetValue(row, out var voucherId))
        {
            NavigationFocus.Remember("Ledger.Row", voucherId.ToString());
        }

        _viewModel.OpenVoucher(row);
    }

    private async Task<TheBook.Core.Audit.AuditNote?> OnAddNoteRequested(DateOnly date, Guid accountId)
    {
        if (XamlRoot is null || _shell.Session is null)
        {
            return null;
        }

        return await AuditNoteDialog.ShowAsync(XamlRoot, _shell.Session, date, accountId);
    }

    private async void OnAddAuditNoteClick(object sender, RoutedEventArgs args) =>
        await _viewModel.AddAuditNoteAsync();

    private void OnAddAuditNoteAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_viewModel.HasStatementAccount)
        {
            return;
        }

        args.Handled = true;
        _ = _viewModel.AddAuditNoteAsync();
    }

    private void OnAccountSearchPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                e.Handled = true;
                _focusStatementWhenLoaded = true;
                _ = _viewModel.OpenFirstSearchResultAsync();
                break;
            case VirtualKey.Down:
                if (_viewModel.SearchResults.Count > 0)
                {
                    e.Handled = true;
                    if (AccountSearchResultsList.SelectedIndex < 0)
                    {
                        AccountSearchResultsList.SelectedIndex = 0;
                    }

                    FocusResultsList();
                }
                break;
            case VirtualKey.Up:
                if (_viewModel.SearchResults.Count > 0)
                {
                    e.Handled = true;
                    AccountSearchResultsList.SelectedIndex = _viewModel.SearchResults.Count - 1;
                    FocusResultsList();
                }
                break;
            case VirtualKey.Escape when !string.IsNullOrWhiteSpace(_viewModel.AccountSearchText):
                _viewModel.AccountSearchText = string.Empty;
                if (sender is TextBox box)
                {
                    box.Text = string.Empty;
                }

                e.Handled = true;
                break;
        }
    }

    private void FocusResultsList() =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            AccountSearchResultsList.UpdateLayout();
            var index = Math.Max(0, AccountSearchResultsList.SelectedIndex);
            if (AccountSearchResultsList.ContainerFromIndex(index) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                AccountSearchResultsList.Focus(FocusState.Keyboard);
            }
        });

    private void OnSearchResultsKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            StatementTable.FocusList();
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            AccountSearchBox.Focus(FocusState.Keyboard);
            AccountSearchBox.SelectAll();
        }
    }

    private void OnAccountSearchResultsSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (AccountSearchResultsList.SelectedItem is LedgerAccountItem item)
        {
            _viewModel.SelectedAccountItem = item;
        }
    }

    /// <summary>
    /// Enter on the account tree loads the highlighted posting account's
    /// statement and moves focus to it; on a group it toggles expansion.
    /// </summary>
    private void OnAccountTreeKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        var item = _viewModel.SelectedAccountItem;
        if (item is null)
        {
            return;
        }

        e.Handled = true;
        if (item.Account.IsGroup)
        {
            if (AccountTree.ContainerFromItem(item) is TreeViewItem container)
            {
                container.IsExpanded = !container.IsExpanded;
            }

            return;
        }

        _focusStatementWhenLoaded = true;
        _ = _viewModel.OpenAccountAsync(item);
    }

    private void OnFindAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        AccountSearchBox.Focus(FocusState.Programmatic);
        AccountSearchBox.SelectAll();
    }

    private void OnExportAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.ExportCsvCommand.CanExecute(null))
        {
            _viewModel.ExportCsvCommand.Execute(null);
        }
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == VirtualKey.Escape && !string.IsNullOrWhiteSpace(_viewModel.AccountSearchText))
        {
            _viewModel.AccountSearchText = string.Empty;
            e.Handled = true;
        }
    }
}
