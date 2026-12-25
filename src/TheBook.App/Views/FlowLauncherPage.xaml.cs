using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The Flows destination: pick a saved template, fill its typed inputs, watch
/// the live voucher preview, and post atomically. Design and edit route into
/// the flow designer through the shell's single content frame.
/// </summary>
public sealed partial class FlowLauncherPage : Page, IFocusLanding, IShortcutHints
{
    private readonly FlowLauncherViewModel _viewModel;
    private AccountPickerDialog? _accountPicker;
    private AccountEditorDialog? _accountEditor;
    private bool _loaded;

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

    public string ShortcutHints =>
        "Ctrl+F Search    ↑ ↓ Choose flow    Enter First input    Ctrl+Enter Post    Ctrl+N Design flow";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            FocusPrimary();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = LoadAndFocusAsync();
    }

    private async Task LoadAndFocusAsync()
    {
        await _viewModel.LoadAsync();
        _loaded = true;
        FocusPrimary();
    }

    private void FocusPrimary() =>
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            SearchBox.SelectAll();
        });

    private void OnRefreshClick(object sender, RoutedEventArgs args)
    {
        _ = _viewModel.LoadAsync();
    }

    private void OnFindAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SearchBox.Focus(FocusState.Keyboard);
        SearchBox.SelectAll();
    }

    private void OnDesignAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.DesignFlowCommand.CanExecute(null))
        {
            _viewModel.DesignFlowCommand.Execute(null);
        }
    }

    private void OnPostAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.PostCommand.CanExecute(null))
        {
            _viewModel.PostCommand.Execute(null);
        }
    }

    private void OnSearchPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        e.Handled = true;
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            var first = FindFirstFocusable(InputsCard);
            if (first is not null)
            {
                first.Focus(FocusState.Keyboard);
            }
            else
            {
                PostButton.Focus(FocusState.Keyboard);
            }
        });
    }

    private static Control? FindFirstFocusable(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Control control &&
                control.IsTabStop &&
                control.IsEnabled &&
                control.Visibility == Visibility.Visible &&
                control is not ScrollViewer)
            {
                return control;
            }

            var nested = FindFirstFocusable(child);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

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
