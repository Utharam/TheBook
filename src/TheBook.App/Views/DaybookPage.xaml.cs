using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The daybook: date window with presets, voucher-type filter, case-insensitive
/// search, rows grouped by date with expandable voucher lines, and keyboard
/// cursor navigation (arrows/Home/End/PgUp/PgDn, Enter opens, Space toggles
/// lines, Ctrl+F focuses search, Alt+F2 focuses the period).
/// </summary>
public sealed partial class DaybookPage : Page, IFocusLanding, IShortcutHints, IPeriodFocus
{
    private const string MemoryKey = "Daybook.Row";

    private readonly DaybookViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private Guid? _currentVoucherId;
    private bool _focusOnReload;
    private bool _loadedOnce;

    public DaybookPage()
    {
        InitializeComponent();

        _viewModel = AppHost.Services.GetRequiredService<DaybookViewModel>();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        DataContext = _viewModel;
        _viewModel.AddNoteRequested += OnAddNoteRequested;
        _viewModel.VoucherRequested += OnVoucherRequested;
        _viewModel.RowsReloaded += OnRowsReloaded;
    }

    public string ShortcutHints =>
        "Vouchers    Enter Open    Space Lines    Alt+2 Copy transaction    Ctrl+F Search    Alt+F2 Period    Alt+N Audit note";

    /// <summary>Alt+2 shell hook: duplicate the selected daybook voucher as a Journal draft.</summary>
    public bool CopySelectedVoucher()
    {
        if (RowsList.SelectedItem is not DaybookVoucherRow row)
        {
            return false;
        }

        _shell.RequestManualJournal(new ManualEntryRequest(VoucherType.Journal, row.VoucherId));
        return true;
    }

    public void FocusPeriod() => PeriodFilter.FocusPreset();

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loadedOnce)
        {
            FocusDaybook();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        var request = args.Parameter switch
        {
            DaybookNavigationRequest typed => typed,
            VoucherType type => new DaybookNavigationRequest(type),
            _ => null,
        };
        _ = LoadAndFocusAsync(request);
    }

    private async Task LoadAndFocusAsync(DaybookNavigationRequest? request = null)
    {
        await _viewModel.LoadAsync(request);
        _loadedOnce = true;
        FocusDaybook();
    }

    private void OnVoucherRequested(VoucherNavigationRequest request)
    {
        NavigationFocus.Remember(MemoryKey, request.VoucherId.ToString());
        _currentVoucherId = request.VoucherId;
        Frame.Navigate(typeof(VoucherDetailPage), request);
    }

    private void OnRowsReloaded()
    {
        if (!_focusOnReload)
        {
            return;
        }

        _focusOnReload = false;
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, FocusDaybook);
    }

    private void OnToggleLines(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is DaybookVoucherRow row)
        {
            _viewModel.ToggleLines(row);
            ReselectVoucher(row.VoucherId);
        }
    }

    private void OnOpenVoucher(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is DaybookVoucherRow row)
        {
            _viewModel.OpenVoucher(row);
        }
    }

    private async void OnOpenNote(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is DaybookAuditNoteRow row && XamlRoot is not null)
        {
            await AuditNoteDetailDialog.ShowAsync(XamlRoot, row.Note);
        }
    }

    private async Task<TheBook.Core.Audit.AuditNote?> OnAddNoteRequested(Guid? voucherId, DateOnly date)
    {
        if (XamlRoot is null || _shell.Session is null)
        {
            return null;
        }

        return await AuditNoteDialog.ShowAsync(
            XamlRoot,
            _shell.Session,
            date,
            voucherId: voucherId,
            voucherLabel: voucherId is Guid id ? $"Linked voucher: {id}" : null);
    }

    private async Task AddAuditNoteFromSelectionAsync()
    {
        var selected = RowsList.SelectedItem as DaybookVoucherRow;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var date = selected is not null && _viewModel.DateForVoucher(selected.VoucherId) is { } voucherDate
            ? voucherDate
            : today;
        await _viewModel.AddAuditNoteAsync(selected?.VoucherId, date);
    }

    private async void OnAddAuditNoteClick(object sender, RoutedEventArgs args) =>
        await AddAuditNoteFromSelectionAsync();

    private void OnAddAuditNoteAccelerator(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _ = AddAuditNoteFromSelectionAsync();
    }

    private void OnShowAllTimeClick(object sender, RoutedEventArgs args)
    {
        _focusOnReload = true;
        if (_viewModel.ShowAllTimeCommand.CanExecute(null))
        {
            _viewModel.ShowAllTimeCommand.Execute(null);
        }
        else
        {
            _focusOnReload = false;
        }
    }

    private void OnShowThisFiscalYearClick(object sender, RoutedEventArgs args)
    {
        _focusOnReload = true;
        if (_viewModel.ShowThisFiscalYearCommand.CanExecute(null))
        {
            _viewModel.ShowThisFiscalYearCommand.Execute(null);
        }
        else
        {
            _focusOnReload = false;
        }
    }

    private void OnFindAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SearchBox.Focus(FocusState.Keyboard);
        SearchBox.SelectAll();
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == VirtualKey.Escape &&
            ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), SearchBox) &&
            !string.IsNullOrWhiteSpace(_viewModel.SearchText))
        {
            _viewModel.SearchText = string.Empty;
            SearchBox.Text = string.Empty;
            e.Handled = true;
        }
    }

    private void OnRowsPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var row = RowsList.SelectedItem as DaybookVoucherRow;
        if (e.Key == VirtualKey.Enter &&
            RowsList.SelectedItem is DaybookAuditNoteRow noteRow &&
            XamlRoot is not null)
        {
            e.Handled = true;
            _ = AuditNoteDetailDialog.ShowAsync(XamlRoot, noteRow.Note);
            return;
        }

        // With only note rows showing, leave arrow keys to the list itself.
        if ((e.Key is VirtualKey.Down or VirtualKey.Up) && VoucherRows().Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Down:
                MoveCursor(1);
                e.Handled = true;
                break;
            case VirtualKey.Up:
                MoveCursor(-1);
                e.Handled = true;
                break;
            case VirtualKey.Home:
                SelectVoucherEnd(first: true);
                e.Handled = true;
                break;
            case VirtualKey.End:
                SelectVoucherEnd(first: false);
                e.Handled = true;
                break;
            case VirtualKey.PageDown:
                MoveCursor(10);
                e.Handled = true;
                break;
            case VirtualKey.PageUp:
                MoveCursor(-10);
                e.Handled = true;
                break;
            case VirtualKey.Enter:
                if (row is not null)
                {
                    e.Handled = true;
                    _viewModel.OpenVoucher(row);
                }
                break;
            case VirtualKey.Space:
                if (row is not null)
                {
                    e.Handled = true;
                    _viewModel.ToggleLines(row);
                    ReselectVoucher(row.VoucherId);
                }
                break;
            case VirtualKey.Right:
                if (row is not null && !row.IsExpanded && row.HasLines)
                {
                    e.Handled = true;
                    _viewModel.ToggleLines(row);
                    ReselectVoucher(row.VoucherId);
                }
                break;
            case VirtualKey.Left:
                if (row is not null && row.IsExpanded)
                {
                    e.Handled = true;
                    _viewModel.ToggleLines(row);
                    ReselectVoucher(row.VoucherId);
                }
                break;
        }
    }

    private List<DaybookVoucherRow> VoucherRows() =>
        _viewModel.Rows.OfType<DaybookVoucherRow>().ToList();

    private void MoveCursor(int delta)
    {
        var rows = VoucherRows();
        if (rows.Count == 0)
        {
            return;
        }

        var current = RowsList.SelectedItem as DaybookVoucherRow ??
            rows.FirstOrDefault(row => row.VoucherId == _currentVoucherId);
        var index = current is null ? -1 : rows.FindIndex(row => row.VoucherId == current.VoucherId);
        var target = index < 0
            ? (delta < 0 ? rows.Count - 1 : 0)
            : (int)Math.Clamp((long)index + delta, 0, rows.Count - 1);
        SelectRow(rows[target], focus: true);
    }

    private void SelectVoucherEnd(bool first)
    {
        var rows = VoucherRows();
        if (rows.Count == 0)
        {
            return;
        }

        SelectRow(first ? rows[0] : rows[^1], focus: true);
    }

    private void FocusDaybook()
    {
        var vouchers = VoucherRows();
        if (vouchers.Count == 0)
        {
            var notes = _viewModel.Rows.OfType<DaybookAuditNoteRow>().ToList();
            if (notes.Count > 0)
            {
                RowsList.SelectedItem = notes[0];
                RowsList.ScrollIntoView(notes[0]);
                _ = DispatcherQueue.TryEnqueue(
                    Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                    () => RowsList.Focus(FocusState.Keyboard));
                return;
            }

            if (ShowAllTimeButton.Visibility == Visibility.Visible)
            {
                ShowAllTimeButton.Focus(FocusState.Keyboard);
            }
            else
            {
                SearchBox.Focus(FocusState.Keyboard);
            }

            return;
        }

        var remembered = NavigationFocus.RecallGuid(MemoryKey);
        DaybookVoucherRow? target = null;
        if (remembered is Guid rememberedId)
        {
            NavigationFocus.Remember(MemoryKey, null);
            target = vouchers.FirstOrDefault(row => row.VoucherId == rememberedId);
        }

        target ??= vouchers.FirstOrDefault(row => row.VoucherId == _currentVoucherId) ?? vouchers[0];
        SelectRow(target, focus: true);
    }

    private void ReselectVoucher(Guid voucherId)
    {
        var row = _viewModel.Rows.OfType<DaybookVoucherRow>()
            .FirstOrDefault(candidate => candidate.VoucherId == voucherId);
        if (row is not null)
        {
            SelectRow(row, focus: true);
        }
    }

    private void SelectRow(DaybookVoucherRow row, bool focus)
    {
        _currentVoucherId = row.VoucherId;
        RowsList.SelectedItem = row;
        RowsList.ScrollIntoView(row);
        if (!focus)
        {
            return;
        }

        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            RowsList.UpdateLayout();
            if (RowsList.ContainerFromItem(row) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                RowsList.Focus(FocusState.Keyboard);
            }
        });
    }
}

/// <summary>Picks the row template: day header, voucher, or expanded line.</summary>
public sealed class DaybookRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? HeaderTemplate { get; set; }

    public DataTemplate? VoucherTemplate { get; set; }

    public DataTemplate? LineTemplate { get; set; }

    public DataTemplate? NoteTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => Select(item);

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => Select(item);

    private DataTemplate? Select(object item) => item switch
    {
        DaybookHeaderRow => HeaderTemplate,
        DaybookVoucherRow => VoucherTemplate,
        DaybookLineRow => LineTemplate,
        DaybookAuditNoteRow => NoteTemplate,
        _ => null,
    };
}
