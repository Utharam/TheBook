using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
public sealed partial class FlowDesignerPage : Page
{
    private readonly FlowDesignerViewModel _viewModel;
    private AccountPickerDialog? _accountPicker;

    public FlowDesignerPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<FlowDesignerViewModel>();
        DataContext = _viewModel;
        Loaded += (_, _) => FitToWindow();
        SizeChanged += (_, _) => FitToWindow();
    }

    /// <summary>
    /// The navigation host measures pages with an unbounded height. Cap the
    /// designer scroller to the visible content area so its preview and the
    /// step canvas scroll inside the window instead of stretching the shell.
    /// </summary>
    private void FitToWindow()
    {
        if (XamlRoot is { } root)
        {
            RootScroll.MaxHeight = Math.Max(480, root.Size.Height - 125);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = _viewModel.OpenAsync(args.Parameter as Guid?);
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
