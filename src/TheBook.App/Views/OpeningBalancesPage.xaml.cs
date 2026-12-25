using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The canonical batch editor. Navigation may carry a focused account id from
/// the first-run prompt (null), the rail, or a COA account action (a Guid).
/// Keyboard: Ctrl+F filters, Up/Down move between rows in the same column,
/// Enter advances to the next row's Debit box, Ctrl+Enter posts.
/// </summary>
public sealed partial class OpeningBalancesPage : Page, IFocusLanding, IShortcutHints
{
    private readonly OpeningBalancesViewModel _viewModel;
    private bool _loaded;

    public OpeningBalancesPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<OpeningBalancesViewModel>();
        DataContext = _viewModel;
    }

    public string ShortcutHints =>
        "Ctrl+F Filter    ↑ ↓ Row    Enter Next row    Ctrl+Enter Post    Esc Back";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            FocusFirstRow();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);

        Guid? focus = args.Parameter is Guid id ? id : null;
        _ = OpenAsync(focus);
    }

    private async Task OpenAsync(Guid? focus)
    {
        await _viewModel.OpenAsync(focus);
        _loaded = true;

        var focused = _viewModel.VisibleRows.FirstOrDefault(row => row.IsFocused) ??
            _viewModel.VisibleRows.FirstOrDefault();
        if (focused is not null)
        {
            FocusCell(focused, "Debit");
        }
        else
        {
            FilterBox.Focus(FocusState.Keyboard);
        }
    }

    private void FocusFirstRow()
    {
        var row = _viewModel.VisibleRows.FirstOrDefault();
        if (row is not null)
        {
            FocusCell(row, "Debit");
        }
        else
        {
            FilterBox.Focus(FocusState.Keyboard);
        }
    }

    private void OnFindAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        FilterBox.Focus(FocusState.Keyboard);
        FilterBox.SelectAll();
    }

    private void OnPostAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_viewModel.PostCommand.CanExecute(null))
        {
            _viewModel.PostCommand.Execute(null);
        }
    }

    private void OnRowsPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var cell = FindTaggedCell(e.OriginalSource as DependencyObject);
        if (cell?.DataContext is not OpeningBalanceRow row)
        {
            return;
        }

        var tag = cell.Tag as string;
        if (tag is not ("Debit" or "Credit"))
        {
            return;
        }

        var index = _viewModel.VisibleRows.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        if (e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            e.Handled = true;
            var target = index + (e.Key == VirtualKey.Up ? -1 : 1);
            if (target >= 0 && target < _viewModel.VisibleRows.Count)
            {
                FocusCell(_viewModel.VisibleRows[target], tag);
            }

            return;
        }

        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            if (index < _viewModel.VisibleRows.Count - 1)
            {
                FocusCell(_viewModel.VisibleRows[index + 1], "Debit");
            }
            else
            {
                PostButton.Focus(FocusState.Keyboard);
            }
        }
    }

    private void FocusCell(OpeningBalanceRow? row, string tag)
    {
        if (row is null)
        {
            return;
        }

        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            RowsList.ScrollIntoView(row);
            RowsList.UpdateLayout();
            var container = RowsList.ContainerFromItem(row) as DependencyObject;
            var cell = FindCellIn(container, row, tag) ?? FindCellIn(RowsList, row, tag);
            if (cell is Control control)
            {
                control.Focus(FocusState.Keyboard);
                if (control is TextBox box)
                {
                    box.SelectAll();
                }
            }
        });
    }

    private static FrameworkElement? FindTaggedCell(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is FrameworkElement element &&
                element.Tag is string tag &&
                tag is "Debit" or "Credit")
            {
                return element;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private static FrameworkElement? FindCellIn(
        DependencyObject? root,
        OpeningBalanceRow row,
        string tag)
    {
        if (root is null)
        {
            return null;
        }

        if (root is FrameworkElement element &&
            ReferenceEquals(element.DataContext, row) &&
            element.Tag is string elementTag &&
            elementTag == tag)
        {
            return element;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var match = FindCellIn(VisualTreeHelper.GetChild(root, i), row, tag);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }
}
