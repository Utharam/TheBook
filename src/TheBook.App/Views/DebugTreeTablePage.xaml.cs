using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook_App.Controls;

namespace TheBook_App.Views;

/// <summary>
/// M0 spike: 1,000 synthetic rows behind a debug page to validate the
/// tree-table control before the production report UI exists.
/// </summary>
public sealed partial class DebugTreeTablePage : Page
{
    private static readonly TreeTableColumn[] Columns =
    [
        new() { Header = "Account", Width = new GridLength(180) },
        new() { Header = "Description", Width = new GridLength(1, GridUnitType.Star) },
        new() { Header = "Debit", Width = new GridLength(110), IsNumeric = true },
        new() { Header = "Credit", Width = new GridLength(110), IsNumeric = true },
        new() { Header = "Balance", Width = new GridLength(130), IsNumeric = true },
    ];

    public DebugTreeTablePage()
    {
        InitializeComponent();

        DebugTable.Columns = Columns;
        DebugTable.SetRows(BuildRows());
    }

    // 20 top groups x (1 group + 7 subgroups x 6 leaves) = 1,000 rows.
    private static IReadOnlyList<TreeTableRow> BuildRows()
    {
        var roots = new List<TreeTableRow>();

        for (var group = 1; group <= 20; group++)
        {
            var children = new List<TreeTableRow>();

            for (var subgroup = 1; subgroup <= 7; subgroup++)
            {
                var leaves = new List<TreeTableRow>();

                for (var leaf = 1; leaf <= 6; leaf++)
                {
                    var debit = (group * 100 + subgroup * 10 + leaf).ToString("D5");
                    leaves.Add(new TreeTableRow(
                        Level: 2,
                        IsGroup: false,
                        IsExpanded: false,
                        Cells:
                        [
                            $"10{group:D2}-{subgroup}{leaf}",
                            $"Leaf account {group}.{subgroup}.{leaf}",
                            debit,
                            "0",
                            debit,
                        ]));
                }

                children.Add(new TreeTableRow(
                    Level: 1,
                    IsGroup: true,
                    IsExpanded: false,
                    Cells:
                    [
                        $"10{group:D2}.{subgroup}",
                        $"Subgroup {group}.{subgroup}",
                        (group * 1000 + subgroup * 36).ToString("N0"),
                        "0",
                        (group * 1000 + subgroup * 36).ToString("N0"),
                    ],
                    leaves));
            }

            // Expand the first two groups so the spike opens showing hierarchy.
            roots.Add(new TreeTableRow(
                Level: 0,
                IsGroup: true,
                IsExpanded: group <= 2,
                Cells:
                [
                    $"1{group:D2}0",
                    $"Group {group}",
                    (group * 8888).ToString("N0"),
                    "0",
                    (group * 8888).ToString("N0"),
                ],
                children));
        }

        return roots;
    }
}
