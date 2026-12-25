using System.Globalization;
using System.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Services;

namespace TheBook_App.Views;

/// <summary>
/// Preview and destination dialog for a Tally XML export. The export plan is
/// built before the dialog opens; choosing a folder checks both target files so
/// nothing is overwritten. Confirming only closes the dialog; the caller writes.
/// </summary>
public sealed class TallyExportDialog : ContentDialog
{
    private const string TargetFilesHint =
        "Target files: " + TallyExportXmlWriter.MastersFileName + " and " +
        TallyExportXmlWriter.TransactionsFileName + " in the chosen folder.";

    private readonly TallyExportPlan _plan;
    private readonly TextBlock _folderText;
    private readonly TextBlock _targetPathText;
    private readonly TextBlock _folderErrorText;
    private readonly Button _chooseFolderButton;
    private bool _folderConflict;

    public TallyExportDialog(TallyExportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        _plan = plan;
        Title = "Export to Tally XML";
        PrimaryButtonText = "Export";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        IsPrimaryButtonEnabled = false;

        var dangerBrush = (Brush)Application.Current.Resources["TheBook.DangerBrush"];
        var warningBrush = (Brush)Application.Current.Resources["TheBook.WarningBrush"];

        _chooseFolderButton = new Button
        {
            Content = "Choose folder…",
        };
        _chooseFolderButton.Click += OnChooseFolderClick;
        _folderText = new TextBlock
        {
            Text = "No folder chosen.",
            TextWrapping = TextWrapping.Wrap,
        };
        _targetPathText = new TextBlock
        {
            Text = TargetFilesHint,
            TextWrapping = TextWrapping.Wrap,
        };
        _folderErrorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = dangerBrush,
            Visibility = Visibility.Collapsed,
        };

        var panel = new StackPanel
        {
            Spacing = 12,
            MinWidth = 420,
        };
        panel.Children.Add(new TextBlock
        {
            Text = BuildSummary(plan),
            TextWrapping = TextWrapping.Wrap,
        });

        if (plan.HasErrors)
        {
            panel.Children.Add(BuildList(
                "Errors (fix these in the book before exporting):", plan.Errors, dangerBrush));
        }

        panel.Children.Add(_chooseFolderButton);
        panel.Children.Add(_folderText);
        panel.Children.Add(_targetPathText);
        panel.Children.Add(_folderErrorText);

        if (plan.Warnings.Count > 0)
        {
            panel.Children.Add(BuildList("Warnings:", plan.Warnings, warningBrush));
        }

        if (plan.Notes.Count > 0)
        {
            panel.Children.Add(BuildList("Notes:", plan.Notes, null));
        }

        panel.Children.Add(new TextBlock
        {
            Text = $"Account mappings ({plan.Mappings.Count})",
            FontWeight = FontWeights.SemiBold,
        });
        panel.Children.Add(BuildMappingList(plan.Mappings));

        Content = new ScrollViewer
        {
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = panel,
        };
    }

    /// <summary>The chosen destination folder, set once a folder is picked.</summary>
    public string? SelectedFolder { get; private set; }

    private async void OnChooseFolderClick(object sender, RoutedEventArgs args)
    {
        _chooseFolderButton.IsEnabled = false;
        try
        {
            var folder = await FileDialogs.PickFolderAsync();
            if (folder is not null)
            {
                ApplyFolder(folder);
            }
        }
        catch (Exception exception)
        {
            SelectedFolder = null;
            _folderConflict = false;
            _folderText.Text = "No folder chosen.";
            _targetPathText.Text = TargetFilesHint;
            SetFolderError($"Could not choose the folder: {exception.Message}");
            UpdatePrimaryButtonState();
        }
        finally
        {
            _chooseFolderButton.IsEnabled = true;
        }
    }

    private void ApplyFolder(string folder)
    {
        SelectedFolder = folder;
        _folderText.Text = $"Folder: {folder}";

        var mastersPath = Path.Combine(folder, TallyExportXmlWriter.MastersFileName);
        var transactionsPath = Path.Combine(folder, TallyExportXmlWriter.TransactionsFileName);
        _targetPathText.Text =
            $"Masters file: {mastersPath}\nTransactions file: {transactionsPath}";

        var existing = new List<string>();
        if (TargetExists(mastersPath))
        {
            existing.Add(TallyExportXmlWriter.MastersFileName);
        }

        if (TargetExists(transactionsPath))
        {
            existing.Add(TallyExportXmlWriter.TransactionsFileName);
        }

        _folderConflict = existing.Count > 0;
        if (_folderConflict)
        {
            var verb = existing.Count == 1 ? "exists" : "exist";
            SetFolderError(
                $"{string.Join(" and ", existing)} already {verb} in this folder. " +
                "Choose another folder; existing files are never overwritten.");
        }
        else
        {
            SetFolderError(null);
        }

        UpdatePrimaryButtonState();
    }

    private void SetFolderError(string? message)
    {
        _folderErrorText.Text = message ?? string.Empty;
        _folderErrorText.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        if (message is not null && _folderErrorText.XamlRoot is not null)
        {
            _folderErrorText.StartBringIntoView();
        }
    }

    private void UpdatePrimaryButtonState()
    {
        IsPrimaryButtonEnabled =
            !_plan.HasErrors &&
            !string.IsNullOrWhiteSpace(SelectedFolder) &&
            !_folderConflict;
    }

    private static bool TargetExists(string path) => File.Exists(path) || Directory.Exists(path);

    private static ScrollViewer BuildMappingList(IReadOnlyList<TallyAccountMapping> mappings)
    {
        var text = "No accounts to map.";
        if (mappings.Count > 0)
        {
            var builder = new StringBuilder();
            foreach (var mapping in mappings)
            {
                builder.Append(mapping.AccountCode).Append(' ')
                    .Append(mapping.BookName).Append(" -> ")
                    .Append(mapping.TallyName).Append(" (")
                    .Append(mapping.Kind).Append(')').AppendLine();
            }

            text = builder.ToString().TrimEnd();
        }

        return new ScrollViewer
        {
            MaxHeight = 200,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
            },
        };
    }

    private static TextBlock BuildList(
        string heading,
        IReadOnlyList<string> items,
        Brush? foreground)
    {
        var builder = new StringBuilder();
        builder.AppendLine(heading);
        foreach (var item in items)
        {
            builder.Append("\u2022 ").AppendLine(item);
        }

        var block = new TextBlock
        {
            Text = builder.ToString().TrimEnd(),
            TextWrapping = TextWrapping.Wrap,
        };
        if (foreground is not null)
        {
            block.Foreground = foreground;
        }

        return block;
    }

    private static string BuildSummary(TallyExportPlan plan)
    {
        var summary = plan.Summary;
        var decimalPlaces = plan.DecimalPlaces is >= 0 and <= 4 ? plan.DecimalPlaces : 2;
        var bookName = string.IsNullOrWhiteSpace(plan.BookName) ? "(unnamed)" : plan.BookName;
        var currency = string.IsNullOrWhiteSpace(plan.Currency) ? "(none)" : plan.Currency;
        var builder = new StringBuilder();

        builder.Append("Book: ").AppendLine(bookName);
        builder.Append("Books start date: ")
            .AppendLine(plan.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        builder.Append("Currency: ").AppendLine(currency);
        builder.Append("Decimal places: ")
            .AppendLine(decimalPlaces.ToString(CultureInfo.InvariantCulture));
        builder.AppendLine();
        builder.Append("Custom groups to create: ")
            .AppendLine(summary.CustomGroupCount.ToString(CultureInfo.CurrentCulture));
        builder.Append("Standard groups referenced: ")
            .AppendLine(summary.StandardGroupCount.ToString(CultureInfo.CurrentCulture));
        builder.Append("Ledgers: ")
            .AppendLine(summary.LedgerCount.ToString(CultureInfo.CurrentCulture));
        builder.Append("Opening balance ledgers: ")
            .AppendLine(summary.OpeningLedgerCount.ToString(CultureInfo.CurrentCulture));
        builder.Append("Opening debit total: ")
            .AppendLine(FormatMoney(summary.OpeningDebitMinor, decimalPlaces, plan.Currency));
        builder.Append("Opening credit total: ")
            .AppendLine(FormatMoney(summary.OpeningCreditMinor, decimalPlaces, plan.Currency));
        builder.AppendLine();

        if (summary.VoucherCounts.Count == 0)
        {
            builder.AppendLine("Vouchers to export: none");
        }
        else
        {
            var total = summary.VoucherCounts.Sum(voucher => voucher.Count);
            builder.Append("Vouchers to export: ")
                .AppendLine(total.ToString(CultureInfo.CurrentCulture));
            foreach (var voucher in summary.VoucherCounts)
            {
                builder.Append("  ").Append(voucher.Type).Append(": ")
                    .AppendLine(voucher.Count.ToString(CultureInfo.CurrentCulture));
            }
        }

        return builder.ToString().TrimEnd();
    }

    private static string FormatMoney(long minorUnits, int decimalPlaces, string currency) =>
        new Money(minorUnits, decimalPlaces, currency).Format(CultureInfo.CurrentCulture);
}
