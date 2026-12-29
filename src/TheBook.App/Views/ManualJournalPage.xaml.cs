using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Controls;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;
using Windows.UI.Core;

namespace TheBook_App.Views;

/// <summary>
/// Draft mode for a new entry (Journal, Receipt, Payment, Contra, Sales or Purchase), using the
/// same voucher-sheet language as the posted voucher view. Navigation
/// parameter: null opens a blank Journal; a bare
/// <see cref="VoucherType"/> opens a blank entry of that type; a
/// <see cref="ManualEntryRequest"/> carries a type and optional duplicate id;
/// a bare <see cref="Guid"/> duplicates that voucher as a Journal.
/// </summary>
public sealed partial class ManualJournalPage : Page, INavigationGuard, IShortcutHints, IPeriodFocus
{
    private readonly ManualJournalViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _leavePromptOpen;
    private bool _leaveApproved;

    public ManualJournalPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new ManualJournalViewModel(_shell);
        DataContext = _viewModel;
        _viewModel.Posted += OnPosted;
        _viewModel.FxEditorAutoOpened += OnFxEditorAutoOpened;
        DraftDateBox.EnterPressed += OnDateEnterPressed;
        ReferenceBox.KeyDown += OnReferenceKeyDown;
        Loaded += (_, _) => UpdateSheetWidth();
        SizeChanged += (_, _) => UpdateSheetWidth();
    }

    public string ShortcutHints
    {
        get
        {
            var hints = "Tab / ↑ ↓ Move    Enter Next    = Balance    D / C Side    ";
            if (_viewModel.IsFxEnabled || _viewModel.Lines.Any(row => row.HasFx))
            {
                hints += "Alt+X FX    ";
            }

            if (_viewModel.IsCostCentresEnabled)
            {
                hints += "Alt+C Cost centre    ";
            }

            if (_viewModel.IsBillByBillEnabled)
            {
                hints += "Alt+B Bill    ";
            }

            return hints + "Ctrl+Del Remove line    F2 Date    F4–F9 Type    Ctrl+Enter Post    Esc Back";
        }
    }

    public void FocusPeriod() => DraftDateBox.FocusInput();

    /// <summary>
    /// A ScrollViewer measures its content freely, so cap the voucher sheet
    /// explicitly and centre it; this keeps the header, sheet, and footer aligned
    /// at every window width (including maximized).
    /// </summary>
    private void UpdateSheetWidth()
    {
        if (DraftSheet is null || ActualWidth <= 0)
        {
            return;
        }

        DraftSheet.Width = Math.Min(1180, Math.Max(320, ActualWidth - 48));
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _viewModel.AttachFeatures();
        _leaveApproved = false;

        var request = args.Parameter switch
        {
            ManualEntryRequest entry => entry,
            VoucherType type => ManualEntryRequest.ForType(type),
            Guid id => ManualEntryRequest.ForDuplicate(id),
            _ => new ManualEntryRequest(),
        };
        _ = OpenAndFocusAsync(request);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs args)
    {
        _viewModel.DetachFeatures();
        base.OnNavigatedFrom(args);
    }

    /// <summary>Prompts before discarding an edited draft; a clean form leaves immediately.</summary>
    public async Task<bool> ConfirmLeaveAsync()
    {
        if (!_viewModel.IsDirty || _leaveApproved)
        {
            return true;
        }

        if (_leavePromptOpen)
        {
            return false;
        }

        _leavePromptOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Discard draft?",
                Content = "This entry has not been posted. Leaving now will discard it.",
                PrimaryButtonText = "Discard",
                CloseButtonText = "Keep editing",
                DefaultButton = ContentDialogButton.Close,
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return false;
            }

            _leaveApproved = true;
            return true;
        }
        finally
        {
            _leavePromptOpen = false;
        }
    }

    private async Task OpenAndFocusAsync(ManualEntryRequest request)
    {
        await _viewModel.OpenAsync(request);
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            DraftDateBox.FocusInput();
        });
    }

    private void OnDateEnterPressed(object? sender, EventArgs args)
    {
        if (IsKeyDown(VirtualKey.Shift))
        {
            EntryTypeBox.Focus(FocusState.Keyboard);
        }
        else
        {
            ReferenceBox.Focus(FocusState.Keyboard);
        }
    }

    private void OnEntryTypePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !EntryTypeBox.IsDropDownOpen && !IsKeyDown(VirtualKey.Shift))
        {
            e.Handled = true;
            DraftDateBox.FocusInput();
        }
    }

    private void OnFxEditorAutoOpened() =>
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (FxBaseBox is not null)
            {
                FxBaseBox.Focus(FocusState.Keyboard);
                FxBaseBox.SelectAll();
            }
        });

    private void OnAmountTextFieldLostFocus(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is JournalLineRow row)
        {
            _viewModel.TryInterpretCurrencyPrefix(row);
        }
    }

    private void OnReferenceKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        e.Handled = true;
        if (IsKeyDown(VirtualKey.Shift))
        {
            DraftDateBox.FocusInput();
        }
        else
        {
            FocusCell(_viewModel.Lines.FirstOrDefault(), "Account");
        }
    }

    private void OnPosted(Voucher voucher) =>
        Frame.Navigate(typeof(VoucherDetailPage), new VoucherNavigationRequest(voucher.Id));

    private void OnAccountChosen(object? sender, AccountChosenEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not JournalLineRow row)
        {
            return;
        }

        row.SetAccount(args.Account);
        _viewModel.AutoFillRowAmount(row);
        FocusCell(row, "Side");
    }

    private void OnFxClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is JournalLineRow row)
        {
            _viewModel.OpenFxEditor(row);
            FocusFxCurrency();
        }
    }

    private async void OnBillClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is JournalLineRow row)
        {
            await OpenBillAllocationAsync(row);
        }
    }

    /// <summary>Opens the bill allocation dialog for one line (Bill button or Alt+B).</summary>
    private async Task OpenBillAllocationAsync(JournalLineRow row)
    {
        var session = _shell.Session;
        if (session is null || row.AccountId is null || !_viewModel.TryGetRowBillAmountMinor(row, out var amountMinor))
        {
            return; // guidance is already in the view model's ErrorText
        }

        if (XamlRoot is null)
        {
            return;
        }

        try
        {
            var (allocations, labels) = await BillAllocationDialog.ShowAsync(
                XamlRoot,
                session,
                row.AccountId.Value,
                row.Side == DebitCredit.Debit,
                amountMinor,
                string.IsNullOrEmpty(row.AccountLabel) ? "This line" : row.AccountLabel,
                DateOnly.FromDateTime(_viewModel.Date.Date),
                _viewModel.GetSignedBillAllocations(row));
            if (allocations is not null)
            {
                _viewModel.ApplyBillAllocations(row, allocations, labels);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            _viewModel.ErrorText = "The bill allocation could not be opened: " + exception.Message;
        }
    }

    private async void OnCcClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is JournalLineRow row)
        {
            await OpenCostCentreAllocationAsync(row);
        }
    }

    /// <summary>Opens the CC split dialog for one line (CC button or Alt+C).</summary>
    private async Task OpenCostCentreAllocationAsync(JournalLineRow row)
    {
        var session = _shell.Session;
        if (session is null || !_viewModel.TryGetRowAmountMinor(row, out var amountMinor))
        {
            return; // guidance is already in the view model's ErrorText
        }

        if (XamlRoot is null)
        {
            return;
        }

        try
        {
            var existing = row.CostAllocations
                .Select(allocation => new TheBook.Core.CostCentres.CostCentreAllocationInput(
                    allocation.CostCentreId,
                    row.Side == DebitCredit.Debit ? -allocation.AmountMinor : allocation.AmountMinor))
                .ToList();
            var (allocations, labels) = await CostCentreAllocationDialog.ShowAsync(
                XamlRoot,
                session,
                row.Side == DebitCredit.Debit,
                amountMinor,
                string.IsNullOrEmpty(row.AccountLabel) ? "This line" : row.AccountLabel,
                existing);
            if (allocations is not null)
            {
                _viewModel.ApplyCostAllocations(row, allocations, labels);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            _viewModel.ErrorText = "The cost centre allocation could not be opened: " + exception.Message;
        }
    }

    private void FocusFxCurrency()
    {
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (FxCurrencyBox is not null)
            {
                FxCurrencyBox.Focus(FocusState.Keyboard);
                FxCurrencyBox.SelectAll();
            }
        });
    }

    private void OnRemoveLine(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is JournalLineRow row)
        {
            RemoveLineAndFocus(row);
        }
    }

    private void RemoveLineAndFocus(JournalLineRow row)
    {
        var index = _viewModel.Lines.IndexOf(row);
        _viewModel.RemoveLineCommand.Execute(row);
        if (_viewModel.Lines.Count > 0)
        {
            FocusCell(_viewModel.Lines[Math.Min(index, _viewModel.Lines.Count - 1)], "Account");
        }
    }

    private void OnAddLineClick(object sender, RoutedEventArgs args) => AddLineAndFocus();

    private void AddLineAndFocus()
    {
        _viewModel.AddLineCommand.Execute(null);
        FocusCell(_viewModel.Lines.LastOrDefault(), "Account");
    }

    private void OnAddLineAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        AddLineAndFocus();
    }

    private async void OnCancelClick(object sender, RoutedEventArgs args) => await LeaveDraftAsync();

    /// <summary>
    /// Esc leaves the draft from anywhere on the sheet. Handling it during the
    /// preview (tunnel) phase stops the focused account AutoSuggestBox or date
    /// box from swallowing Escape before the page can ask about a dirty draft.
    /// </summary>
    private async void OnDraftPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape || _leavePromptOpen)
        {
            return;
        }

        e.Handled = true;
        await LeaveDraftAsync();
    }

    private async Task LeaveDraftAsync()
    {
        if (!await ConfirmLeaveAsync())
        {
            return;
        }

        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
        else
        {
            _shell.RequestNavigation("Home");
        }
    }

    private void OnPostAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.PostCommand.CanExecute(null))
        {
            _viewModel.PostCommand.Execute(null);
        }
        else
        {
            _viewModel.RevealValidationErrors();
        }
    }

    private void OnDateAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        DraftDateBox.FocusInput();
    }

    private void OnTypeAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        var type = sender.Key switch
        {
            VirtualKey.F4 => VoucherType.Contra,
            VirtualKey.F5 => VoucherType.Payment,
            VirtualKey.F6 => VoucherType.Receipt,
            VirtualKey.F7 => VoucherType.Journal,
            VirtualKey.F8 => VoucherType.Sales,
            VirtualKey.F9 => VoucherType.Purchase,
            _ => VoucherType.Journal,
        };

        // Hide-only Sales & Purchase flag: F8/F9 do nothing while it is off.
        if ((type is VoucherType.Sales or VoucherType.Purchase) &&
            !_viewModel.SalesPurchaseEnabled)
        {
            return;
        }

        // Switch in place so the entered lines are preserved (Tally-style).
        if (_viewModel.SelectedType != type)
        {
            _viewModel.SelectedType = type;
        }
    }

    private static readonly string[] LineFieldOrder = ["Account", "Side", "Amount", "Memo"];

    private async void OnLinesPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var cell = FindTaggedCell(e.OriginalSource as DependencyObject);
        if (cell?.DataContext is not JournalLineRow row)
        {
            return;
        }

        var tag = cell.Tag as string;
        if (string.IsNullOrEmpty(tag))
        {
            return;
        }

        var index = _viewModel.Lines.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        var shiftDown = IsKeyDown(VirtualKey.Shift);

        if (cell is AccountComboPicker picker)
        {
            if (picker.IsSuggestionListOpen)
            {
                // AutoSuggestBox owns Up/Down/Enter while its list is open;
                // Shift+Enter still walks back to the previous field.
                if (e.Key == VirtualKey.Enter && shiftDown)
                {
                    e.Handled = true;
                    MoveFromLineField(row, "Account", -1);
                }

                return;
            }

            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                MoveFromLineField(row, "Account", shiftDown ? -1 : 1);
                return;
            }
        }

        if (cell is ComboBox { IsDropDownOpen: false } && e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            MoveFromLineField(row, tag, shiftDown ? -1 : 1);
            return;
        }

        if (e.Key == VirtualKey.B && IsKeyDown(VirtualKey.Menu) && _viewModel.IsBillByBillEnabled && row.IsBillWiseAccount)
        {
            e.Handled = true;
            await OpenBillAllocationAsync(row);
            return;
        }

        if (e.Key == VirtualKey.C && IsKeyDown(VirtualKey.Menu) && _viewModel.IsCostCentresEnabled)
        {
            // Alt+C must win over the plain C side-switch below.
            e.Handled = true;
            await OpenCostCentreAllocationAsync(row);
            return;
        }

        if (e.Key == VirtualKey.X && IsKeyDown(VirtualKey.Menu) && (_viewModel.IsFxEnabled || row.HasFx))
        {
            e.Handled = true;
            _viewModel.OpenFxEditor(row);
            FocusFxCurrency();
            return;
        }

        var controlDown = IsKeyDown(VirtualKey.Control);
        if (controlDown && e.Key is VirtualKey.Delete or VirtualKey.Back)
        {
            e.Handled = true;
            RemoveLineAndFocus(row);
            return;
        }

        if (tag == "Amount" &&
            cell is TextBox { Text.Length: 0 } &&
            (e.Key == (VirtualKey)187 || e.Key == VirtualKey.Add))
        {
            if (_viewModel.AutoBalance(row))
            {
                e.Handled = true;
            }

            return;
        }

        if (cell is ComboBox { IsDropDownOpen: false } && (e.Key == VirtualKey.D || e.Key == VirtualKey.C))
        {
            row.SideIndex = e.Key == VirtualKey.D ? 0 : 1;
            e.Handled = true;
            return;
        }

        if (e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            if (cell is ComboBox { IsDropDownOpen: true })
            {
                return;
            }

            e.Handled = true;
            var target = index + (e.Key == VirtualKey.Up ? -1 : 1);
            if (target >= 0 && target < _viewModel.Lines.Count)
            {
                FocusCell(_viewModel.Lines[target], tag);
            }

            return;
        }

        if (e.Key != VirtualKey.Enter || tag is "Account" or "Remove" || cell is ComboBox)
        {
            return;
        }

        e.Handled = true;
        if (tag == "Amount" && !shiftDown)
        {
            _viewModel.CommitRowAmount(row);
            if (_viewModel.IsFxEditorOpen && ReferenceEquals(_viewModel.SelectedFxRow, row))
            {
                OnFxEditorAutoOpened();
                return;
            }
        }

        MoveFromLineField(row, tag, shiftDown ? -1 : 1);
    }

    private void OnNarrationPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && IsKeyDown(VirtualKey.Shift))
        {
            e.Handled = true;
            FocusCell(_viewModel.Lines.LastOrDefault(), "Memo");
        }
    }

    private void MoveFromLineField(JournalLineRow row, string tag, int direction)
    {
        var rowIndex = _viewModel.Lines.IndexOf(row);
        var fieldIndex = Array.IndexOf(LineFieldOrder, tag);
        if (rowIndex < 0 || fieldIndex < 0)
        {
            return;
        }

        var nextField = fieldIndex + direction;
        if (nextField >= LineFieldOrder.Length)
        {
            nextField = 0;
            rowIndex++;
        }
        else if (nextField < 0)
        {
            nextField = LineFieldOrder.Length - 1;
            rowIndex--;
        }

        if (rowIndex < 0)
        {
            ReferenceBox.Focus(FocusState.Keyboard);
            return;
        }

        if (rowIndex >= _viewModel.Lines.Count)
        {
            NarrationBox.Focus(FocusState.Keyboard);
            return;
        }

        FocusCell(_viewModel.Lines[rowIndex], LineFieldOrder[nextField]);
    }

    private static bool IsKeyDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) ==
        CoreVirtualKeyStates.Down;

    private void FocusCell(JournalLineRow? row, string tag)
    {
        if (row is null)
        {
            return;
        }

        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            LinesList.ScrollIntoView(row);
            LinesList.UpdateLayout();
            var container = LinesList.ContainerFromItem(row) as DependencyObject;
            var cell = FindCellIn(container, row, tag) ?? FindCellIn(LinesList, row, tag);
            if (cell is AccountComboPicker picker)
            {
                picker.FocusInput();
            }
            else if (cell is Control control)
            {
                control.Focus(FocusState.Keyboard);
            }
        });
    }

    private static FrameworkElement? FindTaggedCell(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is FrameworkElement element &&
                element.Tag is string tag &&
                tag is "Account" or "Side" or "Amount" or "Memo" or "Cc" or "Bill" or "Remove")
            {
                return element;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private static FrameworkElement? FindCellIn(
        DependencyObject? root,
        JournalLineRow row,
        string tag)
    {
        if (root is null)
        {
            return null;
        }

        if (root is FrameworkElement element &&
            ReferenceEquals(element.DataContext, row) &&
            element.Tag is string elementTag &&
            elementTag == tag)
        {
            return element;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var match = FindCellIn(VisualTreeHelper.GetChild(root, i), row, tag);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }
}
