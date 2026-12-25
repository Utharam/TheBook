using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using TheBook.Core.Commands;
using Windows.System;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Grouped, keyboard-first command palette. Returns the chosen command, or
/// null when dismissed with Escape or Cancel.
/// </summary>
public sealed partial class CommandPaletteDialog : ContentDialog
{
    private const int PageSize = 8;
    private readonly IReadOnlyList<AppCommand> _commands;
    private readonly CollectionViewSource _groupedCommands = new() { IsSourceGrouped = true };
    private List<AppCommand> _filtered = [];
    private int _selectedIndex = -1;
    private bool _executed;

    public CommandPaletteDialog(IReadOnlyList<AppCommand> commands)
    {
        InitializeComponent();
        ArgumentNullException.ThrowIfNull(commands);

        _commands = commands;
        Opened += OnOpened;

        ApplyFilter(string.Empty);
    }

    /// <summary>The chosen command; set only when the user invokes a command.</summary>
    public AppCommand? SelectedCommand { get; private set; }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        SearchBox.Focus(FocusState.Programmatic);
        SearchBox.SelectAll();

        if (_selectedIndex >= 0)
        {
            SelectIndex(_selectedIndex);
        }
    }

    private void ApplyFilter(string query)
    {
        var filtered = CommandSearch.Filter(_commands, query);
        // GroupBy preserves the rank-ordered group appearance for active queries
        // and the catalog's group order for empty queries, so the top match stays
        // visually first and selected.
        _filtered = filtered.ToList();
        var groups = _filtered
            .GroupBy(command => command.Group)
            .Select(group => new CommandGroupCollection(CommandCatalog.DisplayName(group.Key), group))
            .ToList();

        _groupedCommands.Source = groups;
        CommandList.ItemsSource = _groupedCommands.View;

        if (_filtered.Count > 0)
        {
            EmptyText.Visibility = Visibility.Collapsed;
            CommandList.Visibility = Visibility.Visible;
            SelectIndex(0);
        }
        else
        {
            _selectedIndex = -1;
            CommandList.SelectedItem = null;
            CommandList.Visibility = Visibility.Collapsed;
            EmptyText.Visibility = Visibility.Visible;
        }
    }

    private void SelectIndex(int index)
    {
        if (_filtered.Count == 0)
        {
            return;
        }

        _selectedIndex = Math.Clamp(index, 0, _filtered.Count - 1);
        var command = _filtered[_selectedIndex];
        if (!ReferenceEquals(CommandList.SelectedItem, command))
        {
            CommandList.SelectedItem = command;
        }

        CommandList.ScrollIntoView(command);
    }

    private void MoveSelection(int delta)
    {
        if (_filtered.Count == 0)
        {
            return;
        }

        var start = _selectedIndex < 0 ? 0 : _selectedIndex;
        SelectIndex(start + delta);
    }

    private AppCommand? CurrentCommand() =>
        _selectedIndex >= 0 && _selectedIndex < _filtered.Count
            ? _filtered[_selectedIndex]
            : CommandList.SelectedItem as AppCommand;

    private void ExecuteCommand(AppCommand command)
    {
        if (_executed)
        {
            return;
        }

        _executed = true;
        SelectedCommand = command;
        Hide();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs args) =>
        ApplyFilter(SearchBox.Text);

    private void OnSearchBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                if (CurrentCommand() is { } command)
                {
                    e.Handled = true;
                    ExecuteCommand(command);
                }
                break;
            case VirtualKey.Down:
                if (_filtered.Count > 0)
                {
                    MoveSelection(1);
                    e.Handled = true;
                }
                break;
            case VirtualKey.Up:
                if (_filtered.Count > 0)
                {
                    MoveSelection(-1);
                    e.Handled = true;
                }
                break;
            case VirtualKey.Home:
                if (_filtered.Count > 0)
                {
                    SelectIndex(0);
                    e.Handled = true;
                }
                break;
            case VirtualKey.End:
                if (_filtered.Count > 0)
                {
                    SelectIndex(_filtered.Count - 1);
                    e.Handled = true;
                }
                break;
            case VirtualKey.PageDown:
                if (_filtered.Count > 0)
                {
                    MoveSelection(PageSize);
                    e.Handled = true;
                }
                break;
            case VirtualKey.PageUp:
                if (_filtered.Count > 0)
                {
                    MoveSelection(-PageSize);
                    e.Handled = true;
                }
                break;
        }
    }

    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (CommandList.SelectedItem is AppCommand command)
        {
            var index = _filtered.IndexOf(command);
            if (index >= 0)
            {
                _selectedIndex = index;
            }
        }
    }

    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                if (CurrentCommand() is { } command)
                {
                    e.Handled = true;
                    ExecuteCommand(command);
                }
                break;
            case VirtualKey.Up when _selectedIndex <= 0:
                SearchBox.Focus(FocusState.Keyboard);
                SearchBox.SelectAll();
                e.Handled = true;
                break;
            case VirtualKey.Down:
                MoveSelection(1);
                e.Handled = true;
                break;
            case VirtualKey.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;
            case VirtualKey.Home:
                SelectIndex(0);
                e.Handled = true;
                break;
            case VirtualKey.End:
                SelectIndex(_filtered.Count - 1);
                e.Handled = true;
                break;
            case VirtualKey.PageDown:
                MoveSelection(PageSize);
                e.Handled = true;
                break;
            case VirtualKey.PageUp:
                MoveSelection(-PageSize);
                e.Handled = true;
                break;
        }
    }

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppCommand command)
        {
            ExecuteCommand(command);
        }
    }

    private sealed class CommandGroupCollection(string name, IEnumerable<AppCommand> items) : List<AppCommand>(items)
    {
        public string Name { get; } = name;

        public override string ToString() => Name;
    }
}
