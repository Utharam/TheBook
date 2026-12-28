using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Controls;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Review dialog for a Tally XML import. The book settings are prefilled from
/// the suggested options and stay editable; confirming rebuilds the plan with
/// the edited settings and only accepts it when it has no errors.
/// </summary>
public sealed class TallyImportDialog : ContentDialog
{
    private readonly TextBox _nameBox;
    private readonly TextBox _currencyBox;
    private readonly NumberBox _decimalsBox;
    private readonly NumberBox _fiscalYearBox;
    private readonly SmartDateBox _startDateBox;
    private readonly TextBlock _pathText;
    private readonly TextBlock _summaryText;
    private readonly TextBlock _errorText;
    private readonly bool _hasErrors;

    public TallyImportDialog(
        TallyImportPreview preview,
        string mastersPath,
        string transactionsPath)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentException.ThrowIfNullOrWhiteSpace(mastersPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionsPath);

        _hasErrors = preview.HasErrors;
        var suggested = preview.Options;
        Title = "Import Tally XML";
        PrimaryButtonText = "Import";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        PrimaryButtonClick += OnPrimaryButtonClick;
        IsPrimaryButtonEnabled = !_hasErrors;

        _nameBox = new TextBox
        {
            Header = "Book name",
            Text = suggested.BookName,
        };
        _nameBox.TextChanged += OnNameChanged;
        _currencyBox = new TextBox
        {
            Header = "Currency",
            Text = suggested.Currency,
        };
        _decimalsBox = new NumberBox
        {
            Value = suggested.DecimalPlaces,
            Minimum = 0,
            Maximum = 4,
            SmallChange = 1,
            Header = "Decimal places",
        };
        _fiscalYearBox = new NumberBox
        {
            Value = suggested.FiscalYearStartMonth,
            Minimum = 1,
            Maximum = 12,
            SmallChange = 1,
            Header = "Fiscal year start month",
        };
        _startDateBox = new SmartDateBox
        {
            Header = "Books start date",
            Date = new DateTimeOffset(suggested.BooksStartDate.ToDateTime(TimeOnly.MinValue)),
        };
        _pathText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
        };
        _summaryText = new TextBlock
        {
            Text = BuildSummary(preview, mastersPath, transactionsPath),
            TextWrapping = TextWrapping.Wrap,
        };
        _errorText = new TextBlock
        {
            Text = string.Join("\n", preview.Errors),
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.DangerBrush"],
            TextWrapping = TextWrapping.Wrap,
        };
        UpdatePathText();

        Content = new ScrollViewer
        {
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Spacing = 12,
                MinWidth = 420,
                Children =
                {
                    _nameBox,
                    _currencyBox,
                    _decimalsBox,
                    _fiscalYearBox,
                    _startDateBox,
                    _pathText,
                    _summaryText,
                    _errorText,
                },
            },
        };
    }

    /// <summary>The edited options, set only when Import was confirmed.</summary>
    public TallyImportOptions? Options { get; private set; }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        Options = null;
        if (_hasErrors)
        {
            args.Cancel = true;
            return;
        }

        _errorText.Text = string.Empty;

        if (_decimalsBox.Value is < 0 or > 4 ||
            double.IsNaN(_decimalsBox.Value) ||
            _decimalsBox.Value != Math.Truncate(_decimalsBox.Value))
        {
            args.Cancel = true;
            _errorText.Text = "Decimal places must be a whole number between 0 and 4.";
            return;
        }

        if (_fiscalYearBox.Value is < 1 or > 12 ||
            double.IsNaN(_fiscalYearBox.Value) ||
            _fiscalYearBox.Value != Math.Truncate(_fiscalYearBox.Value))
        {
            args.Cancel = true;
            _errorText.Text = "Fiscal year start month must be a whole number between 1 and 12.";
            return;
        }

        var bookName = _nameBox.Text.Trim();
        if (bookName.Length == 0)
        {
            args.Cancel = true;
            _errorText.Text = "The book name is required.";
            return;
        }

        var currency = _currencyBox.Text.Trim().ToUpperInvariant();
        if (currency.Length == 0)
        {
            args.Cancel = true;
            _errorText.Text = "The currency is required.";
            return;
        }

        var startDate = DateOnly.FromDateTime(_startDateBox.Date.Date);
        if (startDate < new DateOnly(1900, 1, 1))
        {
            args.Cancel = true;
            _errorText.Text = "Books start date must be on or after 1900-01-01.";
            return;
        }

        UpdatePathText();
        Options = new TallyImportOptions(
            bookName,
            currency,
            (int)_decimalsBox.Value,
            (int)_fiscalYearBox.Value,
            startDate);
    }

    private void OnNameChanged(object sender, TextChangedEventArgs args) => UpdatePathText();

    private void UpdatePathText()
    {
        var name = _nameBox.Text.Trim();
        _pathText.Text = string.IsNullOrWhiteSpace(name)
            ? string.Empty
            : $"File: {CompanyLibraryViewModel.ComputeBookPath(name)}";
    }

    private static string BuildSummary(
        TallyImportPreview preview,
        string mastersPath,
        string transactionsPath)
    {
        var options = preview.Options;
        var summary = preview.Summary;
        var builder = new StringBuilder();

        builder.Append("Masters file: ").AppendLine(Path.GetFileName(mastersPath));
        builder.Append("Transactions file: ").AppendLine(Path.GetFileName(transactionsPath));
        builder.Append("Tally company: ")
            .AppendLine(preview.TallyCompanyName ?? "(not named in the files)");
        builder.AppendLine();
        builder.Append("Groups: ").AppendLine(summary.GroupCount.ToString(CultureInfo.CurrentCulture));
        builder.Append("Ledgers: ").AppendLine(summary.LedgerCount.ToString(CultureInfo.CurrentCulture));
        builder.Append("Opening balance lines: ")
            .AppendLine(summary.OpeningLineCount.ToString(CultureInfo.CurrentCulture));

        if (summary.OpeningDifferenceMinor > 0 && summary.OpeningDifferenceSide is { } side)
        {
            var decimalPlaces = options.DecimalPlaces is >= 0 and <= 4 ? options.DecimalPlaces : 2;
            var amount = new Money(summary.OpeningDifferenceMinor, decimalPlaces, options.Currency)
                .Format(CultureInfo.CurrentCulture);
            builder.Append("Opening difference: ").Append(amount).Append(' ').Append(side)
                .AppendLine(" (a balancing ledger will be added)");
        }
        else
        {
            builder.AppendLine("Opening difference: none");
        }

        builder.AppendLine();
        if (summary.ImportedVouchers.Count == 0)
        {
            builder.AppendLine("Vouchers to import: none");
        }
        else
        {
            var total = summary.ImportedVouchers.Sum(voucher => voucher.Count);
            builder.Append("Vouchers to import: ").AppendLine(total.ToString(CultureInfo.CurrentCulture));
            foreach (var voucher in summary.ImportedVouchers)
            {
                builder.Append("  ").Append(voucher.Type).Append(": ")
                    .AppendLine(voucher.Count.ToString(CultureInfo.CurrentCulture));
            }
        }

        builder.AppendLine();
        if (summary.SkippedVouchers.Count == 0)
        {
            builder.AppendLine("Skipped vouchers: none");
        }
        else
        {
            var total = summary.SkippedVouchers.Sum(skipped => skipped.Count);
            builder.Append("Skipped vouchers: ").AppendLine(total.ToString(CultureInfo.CurrentCulture));
            foreach (var skipped in summary.SkippedVouchers)
            {
                var type = string.IsNullOrWhiteSpace(skipped.TallyType)
                    ? "(unnamed type)"
                    : skipped.TallyType;
                builder.Append("  ").Append(type).Append(" (").Append(skipped.Reason).Append("): ")
                    .AppendLine(skipped.Count.ToString(CultureInfo.CurrentCulture));
            }
        }

        if (summary.Notes.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Notes:");
            foreach (var note in summary.Notes)
            {
                builder.Append("\u2022 ").AppendLine(note);
            }
        }

        return builder.ToString().TrimEnd();
    }
}
