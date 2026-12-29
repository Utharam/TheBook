using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook_App.Controls;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Dialog that captures the new company's settings: name, base currency,
/// decimal places, fiscal year start, the books start date, and which default
/// currencies are enabled in the book.
/// </summary>
public sealed class CreateBookDialog : ContentDialog
{
    private readonly TextBox _nameBox;
    private readonly TextBox _currencyBox;
    private readonly NumberBox _decimalsBox;
    private readonly NumberBox _fiscalYearBox;
    private readonly SmartDateBox _startDateBox;
    private readonly TextBlock _errorText;
    private readonly TextBlock _pathText;
    private readonly List<(string Code, CheckBox Box)> _currencyChoices = [];

    public CreateBookDialog()
    {
        Title = "Create book";
        PrimaryButtonText = "Create";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        PrimaryButtonClick += OnPrimaryButtonClick;

        _nameBox = new TextBox { PlaceholderText = "Company name" };
        _nameBox.TextChanged += OnNameChanged;
        _currencyBox = new TextBox
        {
            Header = "Base currency (reporting currency)",
            PlaceholderText = "USD",
            Text = "USD",
            MaxLength = 3,
            CharacterCasing = CharacterCasing.Upper,
        };
        _decimalsBox = new NumberBox
        {
            Value = 2,
            Minimum = 0,
            Maximum = 4,
            SmallChange = 1,
            Header = "Decimal places",
        };
        _fiscalYearBox = new NumberBox
        {
            Value = 1,
            Minimum = 1,
            Maximum = 12,
            SmallChange = 1,
            Header = "Fiscal year start month",
        };
        _startDateBox = new SmartDateBox
        {
            Header = "Books start date",
        };
        _startDateBox.Date = new DateTimeOffset(new DateTime(DateTime.Now.Year, 1, 1));
        _errorText = new TextBlock
        {
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.DangerBrush"],
            TextWrapping = TextWrapping.Wrap,
        };
        _pathText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
        };

        var currencyGrid = new Grid { ColumnSpacing = 12, RowSpacing = 2 };
        currencyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        currencyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var row = 0; row < 6; row++)
        {
            currencyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var index = 0; index < CurrencyCatalog.Defaults.Count; index++)
        {
            var currency = CurrencyCatalog.Defaults[index];
            var checkBox = new CheckBox
            {
                Content = $"{currency.Code} · {currency.Name}",
                IsChecked = true,
                Tag = currency.Code,
                MinWidth = 0,
            };
            _currencyChoices.Add((currency.Code, checkBox));
            Grid.SetRow(checkBox, index / 2);
            Grid.SetColumn(checkBox, index % 2);
            currencyGrid.Children.Add(checkBox);
        }

        var currencyScroll = new ScrollViewer
        {
            MaxHeight = 188,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = currencyGrid,
        };

        Content = new StackPanel
        {
            Spacing = 12,
            MinWidth = 420,
            Children =
            {
                _nameBox,
                _currencyBox,
                new TextBlock
                {
                    Text = "Currencies for this book (default set checked; uncheck any you do not need)",
                    TextWrapping = TextWrapping.Wrap,
                    Style = (Style)Application.Current.Resources["TheBook.HintTextBlockStyle"],
                },
                currencyScroll,
                _decimalsBox,
                _fiscalYearBox,
                _startDateBox,
                _pathText,
                _errorText,
            },
        };
    }

    public bool IsValidated { get; private set; }

    public string CompanyName => _nameBox.Text.Trim();

    public string Currency => _currencyBox.Text.Trim().ToUpperInvariant();

    /// <summary>Base currency plus checked default currencies, normalized and de-duplicated.</summary>
    public IReadOnlyList<string> EnabledCurrencies
    {
        get
        {
            var codes = new List<string>();
            if (CurrencyCatalog.NormalizeCode(Currency) is { } baseCode)
            {
                codes.Add(baseCode);
            }

            foreach (var (code, box) in _currencyChoices)
            {
                if (box.IsChecked == true && !codes.Contains(code, StringComparer.OrdinalIgnoreCase))
                {
                    codes.Add(code);
                }
            }

            return codes;
        }
    }

    public int DecimalPlaces => (int)_decimalsBox.Value;

    public int FiscalYearStartMonth => (int)_fiscalYearBox.Value;

    public DateOnly BooksStartDate => DateOnly.FromDateTime(_startDateBox.Date.Date);

    private void OnNameChanged(object sender, TextChangedEventArgs args)
    {
        var name = _nameBox.Text.Trim();
        _pathText.Text = string.IsNullOrWhiteSpace(name)
            ? string.Empty
            : $"File: {CompanyLibraryViewModel.ComputeBookPath(name)}";
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        IsValidated = false;
        _errorText.Text = string.Empty;

        if (string.IsNullOrWhiteSpace(CompanyName))
        {
            args.Cancel = true;
            _errorText.Text = "Enter a company name.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Currency))
        {
            args.Cancel = true;
            _errorText.Text = "Enter a currency code.";
            return;
        }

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

        IsValidated = true;
    }
}
