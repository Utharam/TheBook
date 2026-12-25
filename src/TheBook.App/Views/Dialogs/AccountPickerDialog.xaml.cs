using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using TheBook.Core;
using Windows.System;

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
        AccountList.SelectionChanged += OnSelectionChanged;
        PrimaryButtonClick += OnPrimaryButtonClick;
        Opened += OnOpened;
        IsPrimaryButtonEnabled = false;

        ApplyFilter(string.Empty);
    }

    /// <summary>The picked account; set only when the dialog was confirmed.</summary>
    public Account? SelectedAccount { get; private set; }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        SearchBox.Focus(FocusState.Programmatic);
        SearchBox.SelectAll();
    }

    private void ApplyFilter(string query)
    {
        var filtered = AccountSearch.Filter(_accounts, query, int.MaxValue);
        AccountList.ItemsSource = filtered;
        CountText.Text = $"{filtered.Count} of {_accounts.Count} posting accounts";

        if (filtered.Count > 0)
        {
            AccountList.SelectedIndex = 0;
        }
        else
        {
            AccountList.SelectedIndex = -1;
        }

        IsPrimaryButtonEnabled = AccountList.SelectedItem is Account;
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs args) =>
        ApplyFilter(SearchBox.Text);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        IsPrimaryButtonEnabled = AccountList.SelectedItem is Account;
    }

    private void OnSearchBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                if (ConfirmSelection())
                {
                    e.Handled = true;
                }
                break;
            case VirtualKey.Down:
                MoveSelection(AccountList.SelectedIndex < 0 ? 0 : AccountList.SelectedIndex + 1);
                e.Handled = AccountList.Items.Count > 0;
                break;
            case VirtualKey.Up:
                MoveSelection(AccountList.SelectedIndex <= 0 ? 0 : AccountList.SelectedIndex - 1);
                e.Handled = AccountList.Items.Count > 0;
                break;
            case VirtualKey.Home:
                MoveSelection(0);
                e.Handled = AccountList.Items.Count > 0;
                break;
            case VirtualKey.End:
                MoveSelection(AccountList.Items.Count - 1);
                e.Handled = AccountList.Items.Count > 0;
                break;
            case VirtualKey.PageDown:
                MoveSelection((AccountList.SelectedIndex < 0 ? 0 : AccountList.SelectedIndex) + 8);
                e.Handled = AccountList.Items.Count > 0;
                break;
            case VirtualKey.PageUp:
                MoveSelection((AccountList.SelectedIndex < 0 ? 0 : AccountList.SelectedIndex) - 8);
                e.Handled = AccountList.Items.Count > 0;
                break;
        }
    }

    private void MoveSelection(int index)
    {
        var count = AccountList.Items.Count;
        if (count == 0)
        {
            return;
        }

        var target = Math.Clamp(index, 0, count - 1);
        if (AccountList.SelectedIndex != target)
        {
            AccountList.SelectedIndex = target;
        }

        if (AccountList.SelectedItem is { } item)
        {
            AccountList.ScrollIntoView(item);
        }
    }

    private bool ConfirmSelection()
    {
        if (AccountList.SelectedItem is not Account account)
        {
            return false;
        }

        SelectedAccount = account;
        Hide();
        return true;
    }

    private void OnAccountListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ConfirmSelection())
        {
            e.Handled = true;
            return;
        }

        // Arrow keys keep working in the list; a fresh Down from the search box
        // never needs to leave it, but Tab can still reach the list for mouse-free use.
        if (e.Key == VirtualKey.Up && AccountList.SelectedIndex <= 0)
        {
            SearchBox.Focus(FocusState.Keyboard);
            e.Handled = true;
        }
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
