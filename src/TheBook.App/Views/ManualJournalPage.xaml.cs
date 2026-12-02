using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;

namespace TheBook_App.Views;

/// <summary>
/// Manual journal entry. The shell button and the Flows placeholder both reach
/// this page through the single content frame; navigation may carry the id of
/// a voucher to duplicate ("Duplicate as journal" from the detail page).
/// </summary>
public sealed partial class ManualJournalPage : Page
{
    private readonly ManualJournalViewModel _viewModel;
    private readonly ShellViewModel _shell;
    private AccountPickerDialog? _accountPicker;

    public ManualJournalPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        _viewModel = new ManualJournalViewModel(_shell);
        DataContext = _viewModel;
        _viewModel.Posted += OnPosted;
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);

        Guid? duplicateOf = args.Parameter is Guid id ? id : null;
        _ = _viewModel.OpenAsync(duplicateOf);
    }

    private void OnPosted(Voucher voucher) =>
        Frame.Navigate(typeof(VoucherDetailPage), voucher.Id);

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
            _viewModel.RemoveLineCommand.Execute(row);
        }
    }
}
