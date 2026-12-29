using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Windows.Input;
using TheBook.Core;
using Windows.System;

namespace TheBook_App.Controls;

/// <summary>
/// One column of a <see cref="TreeTable"/>. Widths are shared between the
/// header and every row, so all columns stay aligned.
/// </summary>
public sealed class TreeTableColumn
{
    public string Header { get; set; } = string.Empty;

    public GridLength Width { get; set; } = new GridLength(1, GridUnitType.Star);

    /// <summary>Numeric cells are right-aligned.</summary>
    public bool IsNumeric { get; set; }
}

/// <summary>
/// Virtualized tree table used by reports and the ledger. Rows come from
/// <see cref="TreeTableFlattener"/>; group rows toggle with a chevron, click,
/// or keyboard. The visible row collection is persistent so focus and selection
/// can be restored after a group expands or collapses.
/// </summary>
public sealed partial class TreeTable : UserControl
{
    public static readonly DependencyProperty ColumnsProperty =
        DependencyProperty.Register(
            nameof(Columns),
            typeof(IList<TreeTableColumn>),
            typeof(TreeTable),
            new PropertyMetadata(null, OnColumnsChanged));

    public static readonly DependencyProperty FooterProperty =
        DependencyProperty.Register(
            nameof(Footer),
            typeof(object),
            typeof(TreeTable),
            new PropertyMetadata(null, OnFooterChanged));

    private const int PageRows = 10;
    private const int LeftBracketKey = 219;
    private const int RightBracketKey = 221;

    private readonly ObservableCollection<TreeTableRow> _visibleRows = [];
    private readonly Dictionary<TreeTableRow, TreeTableRow> _parentByRow =
        new(TreeTableRowReferenceComparer.Instance);
    private IReadOnlyList<TreeTableRow>? _roots;
    private readonly HashSet<TreeTableRow> _expandedRows = new(TreeTableRowReferenceComparer.Instance);
    private ScrollViewer? _rowsScrollViewer;

    public TreeTable()
    {
        InitializeComponent();
        RowsList.ItemsSource = _visibleRows;
        RowsList.ItemClick += OnRowClick;
        RowsList.ContainerContentChanging += OnContainerContentChanging;
        RowsList.SizeChanged += OnRowsSizeChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// Raised for every row click, groups included (a group row click also
    /// toggles it). Report pages use this to drill into an account.
    /// </summary>
    public event Action<TreeTableRow>? RowClicked;

    /// <summary>Raised when Enter or Space activates a leaf row from the keyboard.</summary>
    public event Action<TreeTableRow>? RowActivated;

    /// <summary>Raised after Expand All / Collapse All with the new expanded state.</summary>
    public event Action<bool>? BulkExpandedChanged;

    /// <summary>
    /// Optional command invoked with the toggled group row so a view model can
    /// persist expansion state; the control keeps owning the visual state.
    /// </summary>
    public ICommand? ToggleCommand { get; set; }

    public IList<TreeTableColumn> Columns
    {
        get => (IList<TreeTableColumn>)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    /// <summary>
    /// Optional totals content rendered below the rows inside the table border.
    /// The content owns its column grid; its widths should mirror
    /// <see cref="Columns"/>.
    /// </summary>
    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public TreeTableRow? SelectedRow => RowsList.SelectedItem as TreeTableRow;

    /// <summary>
    /// Sets the tree the table displays. Rows marked <c>IsExpanded</c> start
    /// expanded; toggling afterwards is owned by this control.
    /// </summary>
    public void SetRows(IReadOnlyList<TreeTableRow> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        _roots = roots;
        _expandedRows.Clear();
        SeedExpanded(roots);
        BuildParents(roots, null);
        Refresh(preserveScroll: false, focusRow: null);
    }

    /// <summary>
    /// Selects a row (for example a restored account) and gives it keyboard focus,
    /// expanding collapsed ancestors when the row is currently hidden.
    /// </summary>
    public void SelectAndFocus(TreeTableRow? row)
    {
        if (row is null)
        {
            return;
        }

        if (!_visibleRows.Contains(row))
        {
            var expandedAncestor = false;
            var current = row;
            while (_parentByRow.TryGetValue(current, out var parent))
            {
                if (_expandedRows.Add(parent))
                {
                    expandedAncestor = true;
                }

                current = parent;
            }

            if (expandedAncestor)
            {
                Refresh(preserveScroll: false, focusRow: row);
                return;
            }

            return;
        }

        RowsList.SelectedItem = row;
        RowsList.ScrollIntoView(row);
        FocusRowDeferred(row);
    }

    /// <summary>Focuses the selected row, or the first row when none is selected.</summary>
    public void FocusList()
    {
        if (_visibleRows.Count == 0)
        {
            RowsList.Focus(FocusState.Programmatic);
            return;
        }

        var target = RowsList.SelectedItem as TreeTableRow ?? _visibleRows[0];
        SelectAndFocus(target);
    }

    public void ExpandAll()
    {
        foreach (var group in EnumerateGroups(_roots))
        {
            _ = _expandedRows.Add(group);
        }

        Refresh(preserveScroll: true, focusRow: SelectedRow ?? _visibleRows.FirstOrDefault());
        BulkExpandedChanged?.Invoke(true);
    }

    public void CollapseAll()
    {
        var selected = SelectedRow;
        _expandedRows.Clear();
        Refresh(preserveScroll: true, focusRow: selected ?? _visibleRows.FirstOrDefault());
        BulkExpandedChanged?.Invoke(false);
    }

    /// <summary>
    /// Alt+F1 behavior: expand every group unless every group is already
    /// expanded, in which case collapse them all.
    /// </summary>
    public void ToggleExpandAll()
    {
        var groups = EnumerateGroups(_roots).ToList();
        if (groups.Count == 0)
        {
            return;
        }

        if (groups.All(_expandedRows.Contains))
        {
            CollapseAll();
        }
        else
        {
            ExpandAll();
        }
    }

    private void SeedExpanded(IReadOnlyList<TreeTableRow> rows)
    {
        foreach (var row in rows)
        {
            if (row.IsGroup && row.IsExpanded)
            {
                _ = _expandedRows.Add(row);
            }

            if (row.Children is { Count: > 0 } children)
            {
                SeedExpanded(children);
            }
        }
    }

    private void BuildParents(IReadOnlyList<TreeTableRow> rows, TreeTableRow? parent)
    {
        if (parent is null)
        {
            _parentByRow.Clear();
        }

        foreach (var row in rows)
        {
            if (parent is not null)
            {
                _parentByRow[row] = parent;
            }

            if (row.Children is { Count: > 0 } children)
            {
                BuildParents(children, row);
            }
        }
    }

    private static IEnumerable<TreeTableRow> EnumerateGroups(IReadOnlyList<TreeTableRow>? rows)
    {
        if (rows is null)
        {
            yield break;
        }

        foreach (var row in rows)
        {
            if (row.IsGroup)
            {
                yield return row;
            }

            foreach (var child in EnumerateGroups(row.Children))
            {
                yield return child;
            }
        }
    }

    private void Refresh(bool preserveScroll, TreeTableRow? focusRow)
    {
        double offset = 0;
        if (preserveScroll && _rowsScrollViewer is not null)
        {
            offset = _rowsScrollViewer.VerticalOffset;
        }

        var selected = focusRow ?? RowsList.SelectedItem as TreeTableRow;
        var flat = _roots is null
            ? []
            : TreeTableFlattener.Flatten(_roots, row => _expandedRows.Contains(row));
        var remembered = selected is not null && flat.Contains(selected) ? selected : null;

        // Keep the same ObservableCollection bound to the ListView; rewriting
        // its members avoids swapping ItemsSource and losing UI identity.
        _visibleRows.Clear();
        foreach (var row in flat)
        {
            _visibleRows.Add(row);
        }

        if (remembered is not null)
        {
            RowsList.SelectedItem = remembered;
            RowsList.ScrollIntoView(remembered);
            FocusRowDeferred(remembered);
        }

        if (preserveScroll)
        {
            RowsList.UpdateLayout();
            _rowsScrollViewer?.ChangeView(null, offset, null, disableAnimation: true);
        }

        UpdateHeaderWidth();
    }

    private void FocusRowDeferred(TreeTableRow row)
    {
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            RowsList.UpdateLayout();
            if (RowsList.ContainerFromItem(row) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                RowsList.Focus(FocusState.Keyboard);
            }
        });
    }

    private void ToggleRow(TreeTableRow row)
    {
        if (!_expandedRows.Remove(row))
        {
            _ = _expandedRows.Add(row);
        }

        Refresh(preserveScroll: true, focusRow: row);
        ToggleCommand?.Execute(row);
    }

    private void OnRowClick(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is not TreeTableRow row)
        {
            return;
        }

        if (row.IsGroup)
        {
            ToggleRow(row);
        }
        else
        {
            RowsList.SelectedItem = row;
        }

        RowClicked?.Invoke(row);
    }

    private void OnRowsPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_visibleRows.Count == 0)
        {
            return;
        }

        var current = RowsList.SelectedItem as TreeTableRow;
        var index = current is null ? -1 : _visibleRows.IndexOf(current);
        var control = IsKeyDown(VirtualKey.Control);

        if (control && (int)e.Key == RightBracketKey)
        {
            ExpandAll();
            e.Handled = true;
            return;
        }

        if (control && (int)e.Key == LeftBracketKey)
        {
            CollapseAll();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Down:
                SelectIndex(Math.Min(_visibleRows.Count - 1, Math.Max(0, index + 1)));
                e.Handled = true;
                break;
            case VirtualKey.Up:
                SelectIndex(current is null ? 0 : Math.Max(0, index - 1));
                e.Handled = true;
                break;
            case VirtualKey.Home:
                SelectIndex(0);
                e.Handled = true;
                break;
            case VirtualKey.End:
                SelectIndex(_visibleRows.Count - 1);
                e.Handled = true;
                break;
            case VirtualKey.PageDown:
                SelectIndex(Math.Min(_visibleRows.Count - 1, Math.Max(0, index) + PageRows));
                e.Handled = true;
                break;
            case VirtualKey.PageUp:
                SelectIndex(current is null ? 0 : Math.Max(0, index - PageRows));
                e.Handled = true;
                break;
            case VirtualKey.Right:
                if (current is not null)
                {
                    if (current.IsGroup)
                    {
                        if (!_expandedRows.Contains(current))
                        {
                            ToggleRow(current);
                        }
                        else if (index + 1 < _visibleRows.Count)
                        {
                            SelectIndex(index + 1);
                        }
                    }
                }

                e.Handled = true;
                break;
            case VirtualKey.Left:
                if (current is not null)
                {
                    if (current.IsGroup && _expandedRows.Contains(current))
                    {
                        ToggleRow(current);
                    }
                    else if (_parentByRow.TryGetValue(current, out var parent))
                    {
                        SelectAndFocus(parent);
                    }
                }

                e.Handled = true;
                break;
            case VirtualKey.Space:
            case VirtualKey.Enter:
                if (current is not null)
                {
                    if (current.IsGroup)
                    {
                        ToggleRow(current);
                    }
                    else
                    {
                        RowActivated?.Invoke(current);
                    }
                }

                e.Handled = true;
                break;
        }
    }

    private void SelectIndex(int index)
    {
        if (_visibleRows.Count == 0)
        {
            return;
        }

        var clamped = Math.Clamp(index, 0, _visibleRows.Count - 1);
        SelectAndFocus(_visibleRows[clamped]);
    }

    private static bool IsKeyDown(VirtualKey key) =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key) &
            Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down;

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue)
        {
            return;
        }

        if (args.Item is not TreeTableRow row)
        {
            return;
        }

        if (args.ItemContainer.ContentTemplateRoot is not Grid root)
        {
            return;
        }

        BuildRow(root, row);
    }

    private void BuildRow(Grid root, TreeTableRow row)
    {
        root.Children.Clear();
        root.ColumnDefinitions.Clear();

        var columns = Columns ?? [];
        for (var i = 0; i < columns.Count; i++)
        {
            root.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = columns[i].Width,
            });
        }

        for (var i = 0; i < columns.Count; i++)
        {
            if (i >= row.Cells.Count)
            {
                break;
            }

            var cell = row.Cells[i];
            var text = new TextBlock
            {
                Style = (Style)Resources["TreeTableCellTextBlockStyle"],
                Text = cell,
            };

            if (columns[i].IsNumeric)
            {
                text.HorizontalAlignment = HorizontalAlignment.Right;
                text.Margin = new Thickness(0, 0, 12, 0);
            }

            if (row.IsGroup)
            {
                text.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            }

            if (i == 0)
            {
                var indent = 4 + row.Level * 20;

                if (row.IsGroup)
                {
                    var panel = new Grid { Margin = new Thickness(indent, 0, 0, 0) };
                    panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var chevron = new FontIcon
                    {
                        Glyph = _expandedRows.Contains(row) ? "\uE70D" : "\uE76C",
                        FontSize = 10,
                    };
                    var toggle = new Button
                    {
                        Content = chevron,
                        Style = (Style)Resources["TreeTableChevronButtonStyle"],
                    };
                    AutomationProperties.SetName(toggle, cell);
                    toggle.Click += (_, _) => ToggleRow(row);
                    Grid.SetColumn(toggle, 0);
                    panel.Children.Add(toggle);

                    text.Margin = new Thickness(4, 0, 0, 0);
                    Grid.SetColumn(text, 1);
                    panel.Children.Add(text);

                    Grid.SetColumn(panel, 0);
                    root.Children.Add(panel);
                    continue;
                }

                text.Margin = new Thickness(indent, 0, 0, 0);
            }

            Grid.SetColumn(text, i);
            root.Children.Add(text);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        BuildHeader();
        AttachScrollViewer();
        UpdateHeaderWidth();
    }

    private void OnRowsSizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateHeaderWidth();
    }

    private void UpdateHeaderWidth()
    {
        if (_rowsScrollViewer is null)
        {
            return;
        }

        var scrollBarWidth = Math.Max(0, RowsList.ActualWidth - _rowsScrollViewer.ViewportWidth);
        HeaderGrid.Margin = new Thickness(0, 0, scrollBarWidth, 0);
        FooterHost.Margin = new Thickness(0, 0, scrollBarWidth, 0);
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (_rowsScrollViewer is not null)
        {
            _rowsScrollViewer.ViewChanged -= OnRowsViewChanged;
        }
    }

    private void AttachScrollViewer()
    {
        var scrollViewer = FindDescendant<ScrollViewer>(RowsList);
        if (scrollViewer is null || ReferenceEquals(scrollViewer, _rowsScrollViewer))
        {
            return;
        }

        if (_rowsScrollViewer is not null)
        {
            _rowsScrollViewer.ViewChanged -= OnRowsViewChanged;
        }

        _rowsScrollViewer = scrollViewer;
        scrollViewer.ViewChanged += OnRowsViewChanged;
    }

    private void OnRowsViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (_rowsScrollViewer is not null)
        {
            HeaderTranslate.X = -_rowsScrollViewer.HorizontalOffset;
        }

        UpdateHeaderWidth();
    }

    private void BuildHeader()
    {
        HeaderGrid.Children.Clear();
        HeaderGrid.ColumnDefinitions.Clear();

        var columns = Columns ?? [];
        for (var i = 0; i < columns.Count; i++)
        {
            HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = columns[i].Width,
            });

            var header = new TextBlock
            {
                Style = (Style)Resources["TreeTableHeaderTextBlockStyle"],
                Text = columns[i].Header,
            };

            if (columns[i].IsNumeric)
            {
                header.HorizontalAlignment = HorizontalAlignment.Right;
                header.Margin = new Thickness(0, 0, 12, 0);
            }
            else
            {
                header.Margin = new Thickness(12, 0, 8, 0);
            }

            Grid.SetColumn(header, i);
            HeaderGrid.Children.Add(header);
        }
    }

    private static void OnColumnsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is TreeTable table)
        {
            // Rebuild immediately so column toggles update the sticky header even
            // before the scroll viewer has been attached (or while the page
            // replaces the row set with cells matching the new columns).
            table.BuildHeader();
        }
    }

    private static void OnFooterChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not TreeTable table)
        {
            return;
        }

        table.FooterHost.Content = args.NewValue;
        table.FooterBorder.Visibility = args.NewValue is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static T? FindDescendant<T>(DependencyObject start)
        where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(start);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(start, i);
            if (child is T match)
            {
                return match;
            }

            var result = FindDescendant<T>(child);
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }
}

/// <summary>Reference equality so toggling cannot collide with equal-looking rows.</summary>
internal sealed class TreeTableRowReferenceComparer : IEqualityComparer<TreeTableRow>
{
    public static readonly TreeTableRowReferenceComparer Instance = new();

    public bool Equals(TreeTableRow? x, TreeTableRow? y) => ReferenceEquals(x, y);

    public int GetHashCode(TreeTableRow row) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(row);
}
