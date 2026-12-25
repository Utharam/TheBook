using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// Structured view for one posted voucher: header metadata, page navigation,
/// keyboard-selectable ledger rows, totals and the narration note. Navigation
/// carries a voucher id or a <see cref="VoucherNavigationRequest"/> with its
/// source list for previous/next navigation.
/// </summary>
public sealed partial class VoucherDetailPage : Page
{
    private readonly VoucherDetailViewModel _viewModel;
    private readonly ShellViewModel _shell;

    public VoucherDetailPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new VoucherDetailViewModel(_shell);
        DataContext = _viewModel;
        _viewModel.ReverseRequested += OnReverseRequested;
        _viewModel.DuplicateRequested += OnDuplicateRequested;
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

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);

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
        var dateBox = new DatePicker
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
