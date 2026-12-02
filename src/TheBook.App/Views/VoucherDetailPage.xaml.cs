using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Detail of one voucher: metadata, lines, reversal status and links, and the
/// siblings that belong to the same flow run. Navigation carries the voucher id.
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
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);

        var voucherId = args.Parameter switch
        {
            Guid id => id,
            _ => Guid.Empty,
        };

        if (voucherId == Guid.Empty)
        {
            _viewModel.NotFound = true;
            _viewModel.ErrorText = "No voucher was requested; open one from the daybook or journal.";
            _viewModel.StatusText = string.Empty;
            return;
        }

        _ = _viewModel.LoadAsync(voucherId);
    }

    private void OnDuplicateRequested(Guid voucherId) =>
        Frame.Navigate(typeof(ManualJournalPage), voucherId);

    private Visibility ToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    private Visibility ToInverseVisibility(bool value) =>
        value ? Visibility.Collapsed : Visibility.Visible;

    private void OnOpenReversalLink(object sender, RoutedEventArgs args)
    {
        if (_viewModel.ReversalVoucherId is Guid id)
        {
            Frame.Navigate(typeof(VoucherDetailPage), id);
        }
    }

    private void OnOpenOriginalLink(object sender, RoutedEventArgs args)
    {
        if (_viewModel.OriginalVoucherId is Guid id)
        {
            Frame.Navigate(typeof(VoucherDetailPage), id);
        }
    }

    private void OnOpenSibling(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is VoucherSummaryRow row)
        {
            Frame.Navigate(typeof(VoucherDetailPage), row.VoucherId);
        }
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
