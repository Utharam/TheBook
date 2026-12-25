using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;

namespace TheBook_App.Views;

/// <summary>
/// The flow designer: editable variables, steps, and legs on the left with a
/// sample-value voucher preview and the validator's errors and warnings below.
/// Saving writes a new template definition; past flow runs keep their snapshots.
/// </summary>
public sealed partial class FlowDesignerPage : Page, INavigationGuard, IFocusLanding, IShortcutHints
{
    private readonly FlowDesignerViewModel _viewModel;
    private AccountPickerDialog? _accountPicker;
    private bool _leavePromptOpen;
    private bool _leaveApproved;
    private bool _loaded;

    public FlowDesignerPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<FlowDesignerViewModel>();
        DataContext = _viewModel;
    }

    public string ShortcutHints =>
        "Ctrl+S Save flow    Tab Move between fields    Enter Open picker / dialog    Esc Back";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            NameBox.Focus(FocusState.Keyboard);
            NameBox.SelectAll();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _leaveApproved = false;
        _ = OpenAndFocusAsync(args.Parameter as Guid?);
    }

    private async Task OpenAndFocusAsync(Guid? templateId)
    {
        await _viewModel.OpenAsync(templateId);
        _loaded = true;
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            NameBox.Focus(FocusState.Keyboard);
            NameBox.SelectAll();
        });
    }

    /// <summary>Prompts before discarding unsaved flow edits on navigation or Esc.</summary>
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
                Title = "Discard unsaved flow?",
                Content = "This flow has changes that have not been saved. Leaving now will discard them.",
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

    private void OnSaveAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.SaveCommand.CanExecute(null))
        {
            _viewModel.SaveCommand.Execute(null);
        }
    }

    private async void OnPickParent(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlowVariableRow row)
        {
            return;
        }

        if (await PickAccountAsync(_viewModel.GroupAccounts) is { } account)
        {
            _viewModel.SetParentAccount(row, account);
        }
    }

    private void OnClearParent(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is FlowVariableRow row)
        {
            _viewModel.SetParentAccount(row, null);
        }
    }

    private async void OnPickFixedAccount(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlowLegRow leg)
        {
            return;
        }

        if (await PickAccountAsync(_viewModel.SelectableAccounts) is { } account)
        {
            _viewModel.SetFixedAccount(leg, account);
        }
    }

    private void OnAddLeg(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is FlowStepRow step)
        {
            _viewModel.AddLegCommand.Execute(step);
        }
    }

    private void OnRemoveVariable(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is FlowVariableRow row)
        {
            _viewModel.RemoveVariable(row);
        }
    }

    private void OnRemoveStep(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is FlowStepRow step)
        {
            _viewModel.RemoveStep(step);
        }
    }

    private void OnRemoveLeg(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlowLegRow leg)
        {
            return;
        }

        var step = _viewModel.Steps.FirstOrDefault(candidate => candidate.Lines.Contains(leg));
        if (step is not null)
        {
            _viewModel.RemoveLeg(step, leg);
        }
    }

    private async Task<Account?> PickAccountAsync(IReadOnlyList<Account> accounts)
    {
        if (_accountPicker is not null || accounts.Count == 0)
        {
            return null;
        }

        var dialog = new AccountPickerDialog(accounts) { XamlRoot = XamlRoot };
        _accountPicker = dialog;
        try
        {
            await dialog.ShowAsync();
            return dialog.SelectedAccount;
        }
        finally
        {
            _accountPicker = null;
        }
    }
}
