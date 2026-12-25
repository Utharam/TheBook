using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// Draft mode for a new entry (Journal, Receipt, Payment or Contra), using the
/// same voucher-sheet language as the posted voucher view. Navigation
/// parameter: null opens a blank Journal; a bare
/// <see cref="VoucherType"/> opens a blank entry of that type; a
/// <see cref="ManualEntryRequest"/> carries a type and optional duplicate id;
/// a bare <see cref="Guid"/> duplicates that voucher as a Journal.
/// </summary>
public sealed partial class ManualJournalPage : Page, INavigationGuard
{
    private readonly ManualJournalViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private AccountPickerDialog? _accountPicker;
    private bool _leavePromptOpen;
    private bool _leaveApproved;

    public ManualJournalPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new ManualJournalViewModel(_shell);
        DataContext = _viewModel;
        _viewModel.Posted += OnPosted;
        Loaded += (_, _) => UpdateSheetWidth();
        SizeChanged += (_, _) => UpdateSheetWidth();
    }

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
        FocusCell(_viewModel.Lines.FirstOrDefault(), "Account");
    }

    private void OnPosted(Voucher voucher) =>
        Frame.Navigate(typeof(VoucherDetailPage), new VoucherNavigationRequest(voucher.Id));

    private async void OnPickAccount(object sender, RoutedEventArgs args)
    {
        var row = (sender as FrameworkElement)?.DataContext as JournalLineRow;
        if (row is null)
        {
            return;
        }

        // One picker at a time: a second ShowAsync while the first dialog is
        // still open (e.g. cancelled with no selection) crashes the app.
        if (_accountPicker is not null)
        {
            return;
        }

        if (_viewModel.PostingAccounts.Count == 0)
        {
            _viewModel.StatusText = "No active posting accounts are available.";
            return;
        }

        var dialog = new AccountPickerDialog(_viewModel.PostingAccounts)
        {
            XamlRoot = XamlRoot,
        };
        _accountPicker = dialog;
        try
        {
            await dialog.ShowAsync();
            if (dialog.SelectedAccount is { } account)
            {
                row.SetAccount(account);
                FocusCell(row, "Amount");
            }
        }
        finally
        {
            _accountPicker = null;
        }
    }

    private void OnRemoveLine(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is JournalLineRow row)
        {
            var index = _viewModel.Lines.IndexOf(row);
            _viewModel.RemoveLineCommand.Execute(row);
            if (_viewModel.Lines.Count > 0)
            {
                FocusCell(_viewModel.Lines[Math.Min(index, _viewModel.Lines.Count - 1)], "Account");
            }
        }
    }

    private void OnAddLineClick(object sender, RoutedEventArgs args)
    {
        _viewModel.AddLineCommand.Execute(null);
        FocusCell(_viewModel.Lines.LastOrDefault(), "Account");
    }

    private async void OnCancelClick(object sender, RoutedEventArgs args)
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

    private void OnLinesPreviewKeyDown(object sender, KeyRoutedEventArgs e)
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
        if (index < _viewModel.Lines.Count - 1)
        {
            FocusCell(_viewModel.Lines[index + 1], "Account");
        }
        else
        {
            _viewModel.AddLineCommand.Execute(null);
            FocusCell(_viewModel.Lines.LastOrDefault(), "Account");
        }
    }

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
            if (cell is Control control)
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
                tag is "Account" or "Side" or "Amount" or "Memo" or "Remove")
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
