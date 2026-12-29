using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
/// Structured view for one posted voucher: header metadata, page navigation,
/// keyboard-selectable ledger rows, totals and the narration note. Navigation
/// carries a voucher id or a <see cref="VoucherNavigationRequest"/> with its
/// source list for previous/next navigation.
/// </summary>
public sealed partial class VoucherDetailPage : Page, IFocusLanding, IShortcutHints
{
    private readonly VoucherDetailViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private bool _loaded;

    public VoucherDetailPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new VoucherDetailViewModel(_shell);
        DataContext = _viewModel;
        _viewModel.ReverseRequested += OnReverseRequested;
        _viewModel.DuplicateRequested += OnDuplicateRequested;
        _viewModel.AddNoteRequested += OnAddNoteRequested;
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
        if (VoucherSheet is null || ActualWidth <= 0)
        {
            return;
        }

        VoucherSheet.Width = Math.Min(1180, Math.Max(320, ActualWidth - 48));
    }

    public string ShortcutHints =>
        "Select line    Enter Open ledger    PgUp / PgDn Voucher    Alt+2 / Ctrl+D Duplicate    Alt+R Reverse    Alt+N Audit note    Esc Back";

    /// <summary>Alt+2 shell hook: duplicate the voucher currently on this page as a Journal draft.</summary>
    public bool CopyCurrentVoucher()
    {
        if (!_viewModel.DuplicateAsJournalCommand.CanExecute(null))
        {
            return false;
        }

        _viewModel.DuplicateAsJournalCommand.Execute(null);
        return true;
    }

    private void OnReverseAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.ReverseCommand.CanExecute(null))
        {
            _viewModel.ReverseCommand.Execute(null);
        }
    }

    private void OnDuplicateAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.DuplicateAsJournalCommand.CanExecute(null))
        {
            _viewModel.DuplicateAsJournalCommand.Execute(null);
        }
    }

    private void OnAddAuditNoteAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.AddAuditNoteCommand.CanExecute(null))
        {
            _viewModel.AddAuditNoteCommand.Execute(null);
        }
    }

    private async void OnAddAuditNoteClick(object sender, RoutedEventArgs args) =>
        await _viewModel.AddAuditNoteAsync();

    private async Task<TheBook.Core.Audit.AuditNote?> OnAddNoteRequested()
    {
        var voucher = _viewModel.Voucher;
        if (voucher is null || XamlRoot is null || _shell.Session is null)
        {
            return null;
        }

        return await AuditNoteDialog.ShowAsync(
            XamlRoot,
            _shell.Session,
            voucher.Date,
            _viewModel.SelectedLine?.AccountId,
            voucher.Id,
            voucherLabel: $"Linked voucher: {voucher.Number}");
    }

    private async void OnOpenAuditNote(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is VoucherAuditNoteRow row && XamlRoot is not null)
        {
            await AuditNoteDetailDialog.ShowAsync(XamlRoot, row.Note, voucherLabel: _viewModel.Voucher?.Number);
        }
    }

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            FocusSelectedLine();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _loaded = false;

        VoucherNavigationRequest? request = args.Parameter switch
        {
            VoucherNavigationRequest navigation => navigation,
            Guid id => new VoucherNavigationRequest(id),
            _ => null,
        };

        if (request is null || request.VoucherId == Guid.Empty)
        {
            _viewModel.NotFound = true;
            _viewModel.ErrorText = "No voucher was requested; open one from the daybook or journal.";
            _viewModel.StatusText = string.Empty;
            return;
        }

        _ = LoadAndFocusAsync(request);
    }

    private async Task LoadAndFocusAsync(VoucherNavigationRequest request)
    {
        await _viewModel.LoadAsync(request);
        if (NavigationFocus.RecallInt($"Voucher.{request.VoucherId}.Line") is int remembered)
        {
            NavigationFocus.Remember($"Voucher.{request.VoucherId}.Line", null);
            _viewModel.SelectLineAt(remembered);
        }

        _loaded = true;
        FocusSelectedLine();
    }

    private void OnDuplicateRequested(Guid voucherId) =>
        Frame.Navigate(typeof(ManualJournalPage), voucherId);

    private Visibility ToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    private Visibility ToInverseVisibility(bool value) =>
        value ? Visibility.Collapsed : Visibility.Visible;

    private async void OnOpenReversalLink(object sender, RoutedEventArgs args)
    {
        if (_viewModel.ReversalVoucherId is Guid id)
        {
            await _viewModel.OpenLinkedAsync(id);
            FocusSelectedLine();
        }
    }

    private async void OnOpenOriginalLink(object sender, RoutedEventArgs args)
    {
        if (_viewModel.OriginalVoucherId is Guid id)
        {
            await _viewModel.OpenLinkedAsync(id);
            FocusSelectedLine();
        }
    }

    private async void OnOpenSibling(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is VoucherSummaryRow row)
        {
            await _viewModel.OpenLinkedAsync(row.VoucherId);
            FocusSelectedLine();
        }
    }

    private void OnLineClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is VoucherLineRow row)
        {
            _viewModel.SelectLine(row);
        }
    }

    private async void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter when IsFocusInLines():
                if (_viewModel.SelectedLine is not null)
                {
                    e.Handled = true;
                    OpenSelectedLineLedger();
                }
                break;
            case VirtualKey.PageUp:
                e.Handled = true;
                if (_viewModel.PreviousCommand.CanExecute(null))
                {
                    await _viewModel.PreviousCommand.ExecuteAsync(null);
                    FocusSelectedLine();
                }
                break;
            case VirtualKey.PageDown:
                e.Handled = true;
                if (_viewModel.NextCommand.CanExecute(null))
                {
                    await _viewModel.NextCommand.ExecuteAsync(null);
                    FocusSelectedLine();
                }
                break;
            case VirtualKey.Up:
                if (_viewModel.MoveLineSelection(-1))
                {
                    e.Handled = true;
                    FocusSelectedLine();
                }
                break;
            case VirtualKey.Down:
                if (_viewModel.MoveLineSelection(1))
                {
                    e.Handled = true;
                    FocusSelectedLine();
                }
                break;
            case VirtualKey.Home:
                if (_viewModel.SelectFirstLine())
                {
                    e.Handled = true;
                    FocusSelectedLine();
                }
                break;
            case VirtualKey.End:
                if (_viewModel.SelectLastLine())
                {
                    e.Handled = true;
                    FocusSelectedLine();
                }
                break;
        }
    }

    /// <summary>True when keyboard focus is inside the ledger line list.</summary>
    private bool IsFocusInLines()
    {
        if (XamlRoot is null)
        {
            return false;
        }

        if (FocusManager.GetFocusedElement(XamlRoot) is not DependencyObject focused)
        {
            return false;
        }

        while (focused is not null)
        {
            if (ReferenceEquals(focused, LinesItems))
            {
                return true;
            }

            focused = VisualTreeHelper.GetParent(focused);
        }

        return false;
    }

    /// <summary>Drills from the selected voucher line into that account's ledger statement.</summary>
    private void OpenSelectedLineLedger()
    {
        if (_viewModel.Voucher is not { } voucher || _viewModel.SelectedLine is not { } line)
        {
            return;
        }

        NavigationFocus.Remember(
            $"Voucher.{voucher.Id}.Line",
            _viewModel.SelectedLineIndex.ToString());
        Frame.Navigate(
            typeof(LedgerPage),
            new LedgerNavigationRequest(
                line.AccountId,
                DateOnly.MinValue,
                DateOnly.MaxValue,
                $"Voucher {voucher.Number}"));
    }

    private void FocusSelectedLine()
    {
        var selected = _viewModel.SelectedLine;
        if (selected is null)
        {
            return;
        }

        _ = DispatcherQueue.TryEnqueue(() =>
        {
            LinesItems.UpdateLayout();
            var button = FindLineButton(LinesItems, selected);
            button?.Focus(FocusState.Keyboard);
        });
    }

    private static Button? FindLineButton(DependencyObject root, VoucherLineRow target)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button button && ReferenceEquals(button.DataContext, target))
            {
                return button;
            }

            var match = FindLineButton(child, target);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>Asks for the reversal date and narration; null closes without action.</summary>
    private async Task<ReversalRequest?> OnReverseRequested()
    {
        var dateBox = new SmartDateBox
        {
            Header = "Date",
            Date = DateTimeOffset.Now,
            MinWidth = 200,
        };
        var narrationBox = new TextBox
        {
            Header = "Narration",
            PlaceholderText = "Optional",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinWidth = 420,
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Reverse voucher",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = "A reversal voucher with the opposite lines is posted and the " +
                            "original is marked reversed. This cannot be undone.",
                        TextWrapping = TextWrapping.Wrap,
                    },
                    dateBox,
                    narrationBox,
                },
            },
            PrimaryButtonText = "Reverse",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return null;
        }

        return new ReversalRequest(
            DateOnly.FromDateTime(dateBox.Date.Date),
            narrationBox.Text);
    }
}
