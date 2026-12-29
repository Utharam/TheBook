using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One currency row in the currency master, with display labels.</summary>
public sealed class CurrencyRow
{
    public CurrencyRow(CurrencyInfo info, bool isBase)
    {
        Info = info;
        IsBase = isBase;
    }

    public CurrencyInfo Info { get; }

    public bool IsBase { get; }

    public string Code => Info.Code;

    public string Name => Info.Name;

    public string DecimalsText => Info.DecimalPlaces.ToString(CultureInfo.InvariantCulture);

    public string StatusText => IsBase ? "Base currency" : Info.IsEnabled ? "Enabled" : "Disabled";

    public string ToggleLabel => Info.IsEnabled ? "Disable" : "Enable";

    public bool CanToggle => !IsBase;
}

/// <summary>
/// Per-book currency master: lists seeded default currencies, supports
/// enabling/disabling non-base currencies, and adding a custom currency.
/// </summary>
public partial class CurrenciesViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;

    public CurrenciesViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public ObservableCollection<CurrencyRow> Currencies { get; } = [];

    public bool HasBook => _shell.Session is not null;

    [ObservableProperty]
    public partial string NewCode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewDecimals { get; set; } = "2";

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    public async Task LoadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            Currencies.Clear();
            StatusText = "Open a book to manage its currencies.";
            return;
        }

        try
        {
            var list = await new CurrencyRepository(session).GetCurrenciesAsync(includeDisabled: true);
            Currencies.Clear();
            foreach (var currency in list)
            {
                Currencies.Add(new CurrencyRow(
                    currency,
                    string.Equals(currency.Code, session.Settings.Currency, StringComparison.OrdinalIgnoreCase)));
            }

            ErrorText = string.Empty;
            StatusText = $"{Currencies.Count} currenc{(Currencies.Count == 1 ? "y" : "ies")} · base {session.Settings.Currency}";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ErrorText = "Currencies could not be loaded: " + exception.Message;
        }
    }

    public async Task SaveNewAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        var code = CurrencyCatalog.NormalizeCode(NewCode);
        if (code is null)
        {
            ErrorText = "Currency code must be three letters, for example USD.";
            return;
        }

        if (string.IsNullOrWhiteSpace(NewName))
        {
            ErrorText = "Enter a currency name.";
            return;
        }

        if (!int.TryParse(NewDecimals.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var decimals) ||
            decimals is < 0 or > 4)
        {
            ErrorText = "Decimal places must be a whole number between 0 and 4.";
            return;
        }

        var result = await new CurrencyRepository(session).SaveCurrencyAsync(
            new CurrencyInfo(code, NewName.Trim(), decimals, true));
        if (!result.Success)
        {
            ErrorText = string.Join(" ", result.Errors);
            return;
        }

        NewCode = string.Empty;
        NewName = string.Empty;
        NewDecimals = "2";
        await LoadAsync();
        StatusText = $"Currency {result.Value!.Code} saved.";
    }

    public async Task ToggleEnabledAsync(CurrencyRow row)
    {
        var session = _shell.Session;
        if (session is null || !row.CanToggle)
        {
            return;
        }

        var result = await new CurrencyRepository(session).SetEnabledAsync(
            row.Code, !row.Info.IsEnabled);
        if (!result.Success)
        {
            ErrorText = string.Join(" ", result.Errors);
            return;
        }

        await LoadAsync();
        StatusText = $"{row.Code} {(result.Value!.IsEnabled ? "enabled" : "disabled")}.";
    }
}
