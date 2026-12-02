using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook.Core;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Searchable picker over the book's posting accounts (code + name). Returns
/// the chosen account, or null when cancelled or closed without a selection.
/// </summary>
public sealed partial class AccountPickerDialog : ContentDialog
{
    private readonly IReadOnlyList<Account> _accounts;

    public AccountPickerDialog(IReadOnlyList<Account> accounts)
    {
        InitializeComponent();
        ArgumentNullException.ThrowIfNull(accounts);

        _accounts = accounts;
        SearchBox.TextChanged += OnSearchTextChanged;
        AccountList.SelectionChanged += OnSelectionChanged;
        PrimaryButtonClick += OnPrimaryButtonClick;

        ApplyFilter(string.Empty);
    }

    /// <summary>The picked account; set only when the dialog was confirmed.</summary>
    public Account? SelectedAccount { get; private set; }

    private void ApplyFilter(string query)
    {
        var filtered = _accounts.Where(account =>
            string.IsNullOrWhiteSpace(query) ||
            account.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            account.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        AccountList.ItemsSource = filtered;
        CountText.Text = $"{filtered.Count} of {_accounts.Count} posting accounts";
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs args) =>
        ApplyFilter(SearchBox.Text);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        IsPrimaryButtonEnabled = AccountList.SelectedItem is Account;
    }

    private void OnListDoubleTapped(object sender, DoubleTappedRoutedEventArgs args)
    {
        if (AccountList.SelectedItem is Account account)
        {
            SelectedAccount = account;
            Hide();
        }
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        SelectedAccount = AccountList.SelectedItem as Account;
        if (SelectedAccount is null)
        {
            args.Cancel = true;
        }
    }
}
