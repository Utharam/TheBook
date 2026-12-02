using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Windows.Input;
using TheBook.Core;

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
/// Virtualized tree table for the M0 spike. Rows come from
/// <see cref="TreeTableFlattener"/>; group rows toggle with a chevron or a
/// row click. Keep this behind the debug page — it is not the production
/// report UI.
/// </summary>
public sealed partial class TreeTable : UserControl
{
    public static readonly DependencyProperty ColumnsProperty =
        DependencyProperty.Register(
            nameof(Columns),
            typeof(IList<TreeTableColumn>),
            typeof(TreeTable),
            new PropertyMetadata(null, OnColumnsChanged));

    private IReadOnlyList<TreeTableRow>? _roots;
    private readonly HashSet<TreeTableRow> _expandedRows = new(TreeTableRowReferenceComparer.Instance);
    private ScrollViewer? _rowsScrollViewer;

    public TreeTable()
    {
        InitializeComponent();
        RowsList.ItemClick += OnRowClick;
        RowsList.ContainerContentChanging += OnContainerContentChanging;
        RowsList.SizeChanged += OnRowsSizeChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// Raised for every row click, groups included (a group row click also
    /// toggles it). Report pages use this to open vouchers from a row.
    /// </summary>
    public event Action<TreeTableRow>? RowClicked;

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
    /// Sets the tree the table displays. Rows marked <c>IsExpanded</c> start
    /// expanded; toggling afterwards is owned by this control.
    /// </summary>
    public void SetRows(IReadOnlyList<TreeTableRow> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        _roots = roots;
        _expandedRows.Clear();
        SeedExpanded(roots);
        Refresh(preserveScroll: false);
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

    private void Refresh(bool preserveScroll)
    {
        double offset = 0;
        if (preserveScroll && _rowsScrollViewer is not null)
        {
            offset = _rowsScrollViewer.VerticalOffset;
        }

        RowsList.ItemsSource = _roots is null
            ? null
            : TreeTableFlattener.Flatten(_roots, row => _expandedRows.Contains(row));

        if (preserveScroll)
        {
            RowsList.UpdateLayout();
            _rowsScrollViewer?.ChangeView(null, offset, null, disableAnimation: true);
        }

        UpdateHeaderWidth();
    }

    private void ToggleRow(TreeTableRow row)
    {
        if (!_expandedRows.Remove(row))
        {
            _ = _expandedRows.Add(row);
        }

        Refresh(preserveScroll: true);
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

        RowClicked?.Invoke(row);
    }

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
        if (sender is TreeTable table && table._rowsScrollViewer is not null)
        {
            table.BuildHeader();
        }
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
