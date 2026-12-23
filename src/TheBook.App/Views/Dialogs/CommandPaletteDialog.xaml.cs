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
    private readonly IReadOnlyList<AppCommand> _commands;
    private readonly CollectionViewSource _groupedCommands = new() { IsSourceGrouped = true };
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

        if (CommandList.SelectedItem is { } selected)
        {
            CommandList.ScrollIntoView(selected);
        }
    }

    private void ApplyFilter(string query)
    {
        var filtered = CommandSearch.Filter(_commands, query);
        // GroupBy preserves the rank-ordered group appearance for active queries
        // and the catalog's group order for empty queries, so the top match stays
        // visually first and selected.
        var groups = filtered
            .GroupBy(command => command.Group)
            .Select(group => new CommandGroupCollection(CommandCatalog.DisplayName(group.Key), group))
            .ToList();

        _groupedCommands.Source = groups;
        CommandList.ItemsSource = _groupedCommands.View;

        if (filtered.Count > 0)
        {
            var first = filtered[0];
            EmptyText.Visibility = Visibility.Collapsed;
            CommandList.Visibility = Visibility.Visible;
            CommandList.SelectedItem = first;
            CommandList.ScrollIntoView(first);
        }
        else
        {
            CommandList.SelectedItem = null;
            CommandList.Visibility = Visibility.Collapsed;
            EmptyText.Visibility = Visibility.Visible;
        }
    }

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
        if (e.Key == VirtualKey.Enter && CommandList.SelectedItem is AppCommand command)
        {
            e.Handled = true;
            ExecuteCommand(command);
            return;
        }

        if (e.Key == VirtualKey.Down && CommandList.Visibility == Visibility.Visible && CommandList.Items.Count > 0)
        {
            if (CommandList.SelectedItem is null)
            {
                CommandList.SelectedIndex = 0;
            }

            var index = CommandList.SelectedIndex;
            if (index >= 0 && CommandList.ContainerFromIndex(index) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                CommandList.Focus(FocusState.Keyboard);
            }

            e.Handled = true;
        }
    }

    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && CommandList.SelectedItem is AppCommand command)
        {
            e.Handled = true;
            ExecuteCommand(command);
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
