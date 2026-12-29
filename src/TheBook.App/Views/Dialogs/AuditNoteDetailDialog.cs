using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core.Audit;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Read-only view of one recorded audit note. Notes are append-only, so this
/// dialog offers no edit or delete action. Built in code, like the other
/// small dialogs, and shown over the caller's page.
/// </summary>
public static class AuditNoteDetailDialog
{
    public static async Task ShowAsync(
        XamlRoot xamlRoot,
        AuditNote note,
        string? accountLabel = null,
        string? voucherLabel = null)
    {
        ArgumentNullException.ThrowIfNull(xamlRoot);
        ArgumentNullException.ThrowIfNull(note);

        var panel = new StackPanel { Spacing = 10, MinWidth = 420 };

        AddRow(panel, "Number", note.Number);
        AddRow(panel, "Date", note.Date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture));
        AddRow(panel, "Reason", AuditReasonCodes.DisplayLabel(note.Reason));
        if (!string.IsNullOrWhiteSpace(accountLabel))
        {
            AddRow(panel, "Account", accountLabel);
        }

        if (!string.IsNullOrWhiteSpace(voucherLabel))
        {
            AddRow(panel, "Voucher", voucherLabel);
        }

        AddRow(panel, "Recorded", note.CreatedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm", CultureInfo.CurrentCulture));
        panel.Children.Add(new Border { Height = 1, Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.LineBrush"] });
        panel.Children.Add(new TextBlock
        {
            Text = note.Narrative,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Append-only: this note never affects balances. Corrections require a follow-up note.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
        });

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = "Audit note",
            Content = new ScrollViewer
            {
                Content = panel,
                MaxHeight = 480,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }

    private static void AddRow(StackPanel panel, string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 12,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.InkSecondaryBrush"],
        });
        var valueText = new TextBlock
        {
            Text = value,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
        };
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);
        panel.Children.Add(grid);
    }
}
