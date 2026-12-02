using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;

namespace TheBook_App.Views;

/// <summary>
/// The Flows destination: pick a saved template, fill its typed inputs, watch
/// the live voucher preview, and post atomically. Design and edit route into
/// the flow designer through the shell's single content frame.
/// </summary>
public sealed partial class FlowLauncherPage : Page
{
    private readonly FlowLauncherViewModel _viewModel;
    private AccountPickerDialog? _accountPicker;
    private AccountEditorDialog? _accountEditor;

    public FlowLauncherPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<FlowLauncherViewModel>();
        DataContext = _viewModel;
        _viewModel.DesignFlowRequested += () => Frame.Navigate(typeof(FlowDesignerPage));
        _viewModel.EditFlowRequested += templateId =>
            Frame.Navigate(typeof(FlowDesignerPage), templateId);
        _viewModel.ViewDaybookRequested += () => Frame.Navigate(typeof(DaybookPage));
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.LoadAsync();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs args) =>
        await _viewModel.LoadAsync();

    private async void OnPickAccount(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlowInputRow row ||
            _accountPicker is not null)
        {
            return;
        }

        var accounts = _viewModel.AvailableAccountsFor(row);
        if (accounts.Count == 0)
        {
            _viewModel.StatusText = "No active account satisfies this variable. Create one with New...";
            return;
        }

        var dialog = new AccountPickerDialog(accounts) { XamlRoot = XamlRoot };
        _accountPicker = dialog;
        try
        {
            await dialog.ShowAsync();
            if (dialog.SelectedAccount is { } account)
            {
                _viewModel.SetInputAccount(row, account);
            }
        }
        finally
        {
            _accountPicker = null;
        }
    }

    private async void OnCreateAccount(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlowInputRow row ||
            _accountEditor is not null)
        {
            return;
        }

        var dialog = new AccountEditorDialog(
            _viewModel.CreateAccountDraft(row),
            _viewModel.AllAccounts,
            draft => _viewModel.ValidateNewAccount(row, draft))
        {
            XamlRoot = XamlRoot,
        };
        _accountEditor = dialog;
        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || dialog.Draft is not { } draft)
            {
                return;
            }

            var error = await _viewModel.CreateAccountForInputAsync(row, draft);
            if (error is not null)
            {
                _viewModel.ErrorText = error;
            }
        }
        finally
        {
            _accountEditor = null;
        }
    }
}
