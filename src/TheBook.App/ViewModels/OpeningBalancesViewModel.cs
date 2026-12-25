using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dapper;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One posting account in the opening-balance batch editor.</summary>
public sealed partial class OpeningBalanceRow : ObservableObject
{
    public OpeningBalanceRow(Guid accountId, string code, string name)
    {
        AccountId = accountId;
        Code = code;
        Name = name;
    }

    public Guid AccountId { get; }

    public string Code { get; }

    public string Name { get; }

    [ObservableProperty]
    public partial string DebitInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CreditInput { get; set; } = string.Empty;

    public bool IsFocused { get; init; }

    public bool IsLocked { get; init; }

    public double InputOpacity => IsLocked ? 0.65 : 1.0;

    /// <summary>Visible mark used by the account shortcut to highlight its row.</summary>
    public string FocusMarker => IsFocused ? "\u25C0" : string.Empty;
}

/// <summary>
/// The single batch editor used by every "Set opening balance" entry point.
/// Inputs are major currency amounts; the builder and PostingService own the
/// minor-unit arithmetic, balance check, date and one-voucher-only rule.
/// </summary>
public partial class OpeningBalancesViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyDictionary<Guid, Account> _accounts = new Dictionary<Guid, Account>();
    private OpeningBalanceResult? _result;
    private Guid? _existingOpeningId;
    private BookSettings? _settings;

    public OpeningBalancesViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public ObservableCollection<OpeningBalanceRow> Rows { get; } = [];

    /// <summary>Rows after the account filter / focused-account restriction; bound to the list.</summary>
    public ObservableCollection<OpeningBalanceRow> VisibleRows { get; } = [];

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    partial void OnFilterTextChanged(string value)
    {
        ApplyFilter();
        OnPropertyChanged(nameof(CanShowAllAccounts));
    }

    [ObservableProperty]
    public partial bool HasExistingOpening { get; set; }

    [ObservableProperty]
    public partial string ExistingOpeningText { get; set; } = string.Empty;

    /// <summary>Show-all is offered only while a focused-account or text filter is narrowing the list.</summary>
    public bool CanShowAllAccounts => FocusAccountId is not null || !string.IsNullOrWhiteSpace(FilterText);

    [RelayCommand]
    private void OpenExisting()
    {
        if (_existingOpeningId is Guid id)
        {
            _shell.RequestVoucher(id);
        }
    }

    [ObservableProperty]
    public partial long DifferenceMinor { get; set; }

    [ObservableProperty]
    public partial long SignedDifferenceMinor { get; set; }

    [ObservableProperty]
    public partial string DifferenceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanPost { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Guid? FocusAccountId { get; set; }

    [ObservableProperty]
    public partial string FocusAccountText { get; set; } = string.Empty;

    public string OpeningDateText => _settings is null
        ? string.Empty
        : _settings.BooksStartDate.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);

    /// <summary>Loads the batch, optionally highlighting one account's row.</summary>
    public async Task OpenAsync(Guid? focusAccountId = null)
    {
        FocusAccountId = focusAccountId;
        OnPropertyChanged(nameof(CanShowAllAccounts));

        var session = _shell.Session;
        if (session is null)
        {
            ClearRows();
            _accounts = new Dictionary<Guid, Account>();
            _settings = null;
            FocusAccountText = string.Empty;
            HasExistingOpening = false;
            ExistingOpeningText = string.Empty;
            ErrorText = "Open a book before setting opening balances.";
            StatusText = string.Empty;
            CanPost = false;
            PostCommand.NotifyCanExecuteChanged();
            return;
        }

        _settings = session.Settings;
        var accounts = (await new AccountRepository(session).GetAllAsync())
            .Where(account => !account.IsGroup && account.IsActive)
            .ToList();
        _accounts = accounts.ToDictionary(account => account.Id);

        var focused = focusAccountId is Guid focusId && _accounts.TryGetValue(focusId, out var focusedAccount)
            ? focusedAccount
            : null;
        FocusAccountText = focused is null
            ? string.Empty
            : $"Highlighted account: {focused.Code} {focused.Name}";

        var storedId = await session.Connection.ExecuteScalarAsync<string?>(
            new CommandDefinition(
                """
                SELECT id FROM vouchers
                WHERE type = 'Opening' AND is_reversed = 0 AND is_reversal = 0
                LIMIT 1;
                """));
        _existingOpeningId = Guid.TryParseExact(storedId, "N", out var parsed) ? parsed : null;

        var signedByAccount = new Dictionary<Guid, long>();
        string? existingNumber = null;
        if (_existingOpeningId is Guid id)
        {
            var existing = await new VoucherRepository(session).GetAsync(id);
            existingNumber = existing?.Number;
            foreach (var line in existing?.Lines ?? [])
            {
                signedByAccount[line.AccountId] =
                    signedByAccount.GetValueOrDefault(line.AccountId) + line.AmountMinor;
            }
        }

        ClearRows();
        foreach (var account in accounts)
        {
            signedByAccount.TryGetValue(account.Id, out var signed);
            var row = new OpeningBalanceRow(account.Id, account.Code, account.Name)
            {
                IsFocused = focusAccountId == account.Id,
                IsLocked = _existingOpeningId is not null,
            };

            if (signed < 0)
            {
                row.DebitInput = FormatMinor(-signed, session.Settings);
            }
            else if (signed > 0)
            {
                row.CreditInput = FormatMinor(signed, session.Settings);
            }

            row.PropertyChanged += OnRowChanged;
            Rows.Add(row);
        }

        HasExistingOpening = _existingOpeningId is not null;
        ExistingOpeningText = _existingOpeningId is null
            ? string.Empty
            : string.IsNullOrWhiteSpace(existingNumber)
                ? "Open opening voucher"
                : $"Open {existingNumber}";
        StatusText = _existingOpeningId is null
            ? $"Enter one balanced opening voucher dated {OpeningDateText}."
            : $"Opening voucher {existingNumber} already exists. Reverse it before posting a new one.";
        FilterText = string.Empty;
        ApplyFilter();
        Recalculate();
    }

    private void ApplyFilter()
    {
        var query = FilterText.Trim();
        VisibleRows.Clear();
        foreach (var row in Rows)
        {
            if (FocusAccountId is Guid focusId && row.AccountId != focusId)
            {
                continue;
            }

            if (query.Length > 0 &&
                !row.Code.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !row.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            VisibleRows.Add(row);
        }

        OnPropertyChanged(nameof(CanShowAllAccounts));
    }

    [RelayCommand(CanExecute = nameof(CanPost))]
    private async Task PostAsync()
    {
        var session = _shell.Session;
        if (session is null || _result?.Draft is null)
        {
            return;
        }

        ErrorText = string.Empty;
        var result = await new PostingService(session).PostOpeningAsync(_result.Draft);
        if (!result.Success)
        {
            ErrorText = string.Join(" ", result.Errors);
            return;
        }

        await OpenAsync(FocusAccountId);
        StatusText = $"Opening voucher {result.Voucher!.Number} posted.";
    }

    [RelayCommand]
    private void ClearFocus()
    {
        FocusAccountId = null;
        FilterText = string.Empty;
        FocusAccountText = string.Empty;
        ApplyFilter();
        OnPropertyChanged(nameof(CanShowAllAccounts));
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(OpeningBalanceRow.DebitInput) or nameof(OpeningBalanceRow.CreditInput))
        {
            Recalculate();
        }
    }

    private void Recalculate()
    {
        if (_settings is null)
        {
            return;
        }

        var inputs = new List<OpeningBalanceInput>();
        var errors = new List<string>();
        foreach (var row in Rows)
        {
            var hasDebit = !string.IsNullOrWhiteSpace(row.DebitInput);
            var hasCredit = !string.IsNullOrWhiteSpace(row.CreditInput);
            if (hasDebit && hasCredit)
            {
                errors.Add($"{row.Code}: enter an amount on only one side.");
                continue;
            }

            if (!hasDebit && !hasCredit)
            {
                continue;
            }

            var text = hasDebit ? row.DebitInput : row.CreditInput;
            if (!OpeningBalanceAmount.TryParseMinor(
                    text,
                    _settings.DecimalPlaces,
                    CultureInfo.CurrentCulture,
                    out var minor) || minor == 0)
            {
                errors.Add($"{row.Code}: enter a positive amount.");
                continue;
            }

            inputs.Add(new OpeningBalanceInput(
                row.AccountId,
                hasDebit ? DebitCredit.Debit : DebitCredit.Credit,
                minor));
        }

        _result = OpeningBalanceBuilder.Build(inputs, _accounts, _settings);
        DifferenceMinor = _result.DifferenceMinor;
        SignedDifferenceMinor = _result.SignedDifferenceMinor;

        var magnitude = new Money(_result.DifferenceMinor, _settings.DecimalPlaces, _settings.Currency)
            .Format(CultureInfo.CurrentCulture);
        DifferenceText = inputs.Count == 0
            ? "No amounts entered"
            : _result.DifferenceMinor == 0
                ? $"{magnitude} — balanced"
                : $"{magnitude} excess {(_result.SignedDifferenceMinor < 0 ? "Dr" : "Cr")}";

        errors.AddRange(_result.Errors);
        ErrorText = string.Join("  ", errors.Take(4));
        CanPost = errors.Count == 0 && _result.IsBalanced && _existingOpeningId is null;
        PostCommand.NotifyCanExecuteChanged();
    }

    private void ClearRows()
    {
        foreach (var row in Rows)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        Rows.Clear();
        VisibleRows.Clear();
        _result = null;
        ErrorText = string.Empty;
        DifferenceMinor = 0;
        SignedDifferenceMinor = 0;
        DifferenceText = string.Empty;
        CanPost = false;
        PostCommand.NotifyCanExecuteChanged();
    }

    private static string FormatMinor(long minor, BookSettings settings) =>
        new Money(Math.Abs(minor), settings.DecimalPlaces, settings.Currency)
            .Format(CultureInfo.CurrentCulture);
}
