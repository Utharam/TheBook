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
/// Tree editor for the chart of accounts. The single content frame owns this
/// page; the account shortcut routes through the shell to the same opening
/// balances editor as every other entry point.
/// </summary>
public sealed partial class ChartOfAccountsPage : Page
{
    private readonly ChartOfAccountsViewModel _viewModel;

    public ChartOfAccountsPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<ChartOfAccountsViewModel>();
        DataContext = _viewModel;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _viewModel.EditRequested -= OnEditRequested;
        _viewModel.EditRequested += OnEditRequested;
        _ = _viewModel.LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        _viewModel.EditRequested -= OnEditRequested;
        base.OnNavigatedFrom(e);
    }

    private async Task<AccountDraft?> OnEditRequested(AccountDraft draft)
    {
        var dialog = new AccountEditorDialog(draft, _viewModel.Accounts, _viewModel.Validate)
        {
            XamlRoot = XamlRoot,
        };
        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? dialog.Draft : null;
    }

    private void OnSelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args) =>
        _viewModel.SelectedAccount = args.AddedItems.FirstOrDefault() as AccountNode;

    private void OnRowContextRequested(object sender, ContextRequestedEventArgs args)
    {
        if (NodeFrom(sender) is { } node)
        {
            _viewModel.SelectedAccount = node;
        }
    }

    private void OnAddChildGroup(object sender, RoutedEventArgs args) =>
        _ = _viewModel.AddGroupCommand.ExecuteAsync(NodeFrom(sender));

    private void OnAddChildAccount(object sender, RoutedEventArgs args) =>
        _ = _viewModel.AddAccountCommand.ExecuteAsync(NodeFrom(sender));

    private void OnEdit(object sender, RoutedEventArgs args) =>
        _ = _viewModel.EditCommand.ExecuteAsync(NodeFrom(sender));

    private void OnDeactivate(object sender, RoutedEventArgs args) =>
        _ = _viewModel.DeactivateCommand.ExecuteAsync(NodeFrom(sender));

    private void OnSetOpeningBalance(object sender, RoutedEventArgs args) =>
        _viewModel.SetOpeningBalanceCommand.Execute(NodeFrom(sender));

    private AccountNode? NodeFrom(object sender) =>
        (sender as FrameworkElement)?.DataContext as AccountNode ?? _viewModel.SelectedAccount;
}
