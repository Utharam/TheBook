using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// Shared flyout content listing saved views for one report screen, with
/// keyboard apply (arrow keys + Enter), Save current (Ctrl+L), and inline
/// delete confirmation.
/// </summary>
public sealed partial class SavedViewsPanel : UserControl
{
    private IReadOnlyList<SavedViewItem> _items = [];
    private SavedViewItem? _pendingDelete;

    public SavedViewsPanel()
    {
        InitializeComponent();
    }

    public event Action? SaveCurrentRequested;

    public event Action<SavedViewItem>? ApplyRequested;

    public event Action<SavedViewItem>? DeleteRequested;

    public event Action? CloseRequested;

    public void SetItems(IReadOnlyList<SavedViewItem> items)
    {
        _items = items;
        ViewsList.ItemsSource = items;
        var hasItems = items.Count > 0;
        EmptyHintText.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        ViewsList.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        CancelPendingDelete();
    }

    public void FocusInitialControl()
    {
        CancelPendingDelete();
        if (_items.Count > 0)
        {
            if (ViewsList.SelectedIndex < 0)
            {
                ViewsList.SelectedIndex = 0;
            }

            ViewsList.Focus(FocusState.Keyboard);
        }
        else
        {
            SaveCurrentButton.Focus(FocusState.Keyboard);
        }
    }

    private void OnSaveCurrentClick(object sender, RoutedEventArgs e) =>
        SaveCurrentRequested?.Invoke();

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SavedViewItem item)
        {
            CancelPendingDelete();
            ApplyRequested?.Invoke(item);
        }
    }

    private void OnViewsListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is Button || ViewsList.SelectedItem is not SavedViewItem item)
        {
            return;
        }

        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            CancelPendingDelete();
            ApplyRequested?.Invoke(item);
        }
        else if (e.Key == VirtualKey.Delete)
        {
            e.Handled = true;
            PromptDelete(item);
        }
    }

    private void OnDeleteButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid id } &&
            _items.FirstOrDefault(i => i.Id == id) is { } item)
        {
            PromptDelete(item);
        }
    }

    private void PromptDelete(SavedViewItem item)
    {
        _pendingDelete = item;
        ConfirmDeleteText.Text = $"Delete saved view \"{item.Name}\"?";
        ConfirmDeletePanel.Visibility = Visibility.Visible;
        ConfirmDeleteButton.Focus(FocusState.Keyboard);
    }

    private void CancelPendingDelete()
    {
        _pendingDelete = null;
        ConfirmDeletePanel.Visibility = Visibility.Collapsed;
    }

    private void OnCancelDeleteClick(object sender, RoutedEventArgs e)
    {
        CancelPendingDelete();
        if (_items.Count > 0)
        {
            ViewsList.Focus(FocusState.Keyboard);
        }
    }

    private void OnConfirmDeleteClick(object sender, RoutedEventArgs e)
    {
        var item = _pendingDelete;
        CancelPendingDelete();
        if (item is not null)
        {
            DeleteRequested?.Invoke(item);
        }
    }

    private void OnPanelKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.L && IsControlDown())
        {
            e.Handled = true;
            SaveCurrentRequested?.Invoke();
            return;
        }

        if (e.Key != VirtualKey.Escape)
        {
            return;
        }

        e.Handled = true;
        if (_pendingDelete is not null)
        {
            CancelPendingDelete();
            if (_items.Count > 0)
            {
                ViewsList.Focus(FocusState.Keyboard);
            }
            return;
        }

        CloseRequested?.Invoke();
    }

    private static bool IsControlDown() =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control) &
            Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down;
}
