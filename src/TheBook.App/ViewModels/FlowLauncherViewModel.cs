using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Core.Flow;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One variable input in the launcher form.</summary>
public sealed partial class FlowInputRow : ObservableObject
{
    private Account? _account;

    public FlowInputRow(FlowVariable variable, BookSettings settings)
    {
        Variable = variable;
        Required = variable.Required;
        DateValue = new DateTimeOffset(settings.BooksStartDate.ToDateTime(TimeOnly.MinValue));

        if (variable.Type == FlowVariableType.Date &&
            variable.DefaultValue is { } dateText &&
            DateOnly.TryParseExact(
                dateText,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var defaultDate) &&
            defaultDate >= settings.BooksStartDate)
        {
            DateValue = new DateTimeOffset(defaultDate.ToDateTime(TimeOnly.MinValue));
        }

        if (variable.Type == FlowVariableType.Text && variable.DefaultValue is { } text)
        {
            TextValue = text;
        }

        if (variable.Type == FlowVariableType.Money &&
            OpeningBalanceAmount.TryParseMinor(
                variable.DefaultValue,
                settings.DecimalPlaces,
                CultureInfo.CurrentCulture,
                out var minor) &&
            minor > 0)
        {
            MoneyValue = new Money(minor, settings.DecimalPlaces, settings.Currency)
                .Format(CultureInfo.CurrentCulture);
        }
    }

    public FlowVariable Variable { get; }

    public string Key => Variable.Key;

    public string Label => Variable.Label;

    public string TypeHint => Variable.Type switch
    {
        FlowVariableType.Account => "Account",
        FlowVariableType.Text => "Text",
        FlowVariableType.Date => "Date",
        FlowVariableType.Money => "Money",
        _ => string.Empty,
    };

    public bool IsAccount => Variable.Type == FlowVariableType.Account;

    public bool IsText => Variable.Type == FlowVariableType.Text;

    public bool IsDate => Variable.Type == FlowVariableType.Date;

    public bool IsMoney => Variable.Type == FlowVariableType.Money;

    public bool Required { get; }

    public string RequirementText => Required ? "Required" : "Optional";

    public string ConstraintText
    {
        get
        {
            if (Variable.AccountConstraint is not { } constraint)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            if (constraint.AccountType is { } type)
            {
                parts.Add($"{type} only");
            }

            if (constraint.ParentAccountId is not null)
            {
                parts.Add("under the constrained parent");
            }

            if (constraint.LeafOnly)
            {
                parts.Add("leaf posting accounts");
            }

            if (constraint.ActiveOnly)
            {
                parts.Add("active only");
            }

            return string.Join(", ", parts);
        }
    }

    public Guid? AccountId => _account?.Id;

    public string AccountLabel => _account is null
        ? "Choose account..."
        : $"{_account.Code} {_account.Name}";

    [ObservableProperty]
    public partial string TextValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MoneyValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTimeOffset DateValue { get; set; }

    public Account? Account => _account;

    public void SetAccount(Account? account)
    {
        _account = account;
        OnPropertyChanged(nameof(Account));
        OnPropertyChanged(nameof(AccountId));
        OnPropertyChanged(nameof(AccountLabel));
    }
}

public sealed record LauncherPreviewLine(string AccountLabel, string SideText, string AmountText, string Memo);

public sealed record LauncherPreviewVoucher(
    string Header,
    string DateText,
    string Narration,
    string Reference,
    string DebitText,
    string CreditText,
    string BalanceText,
    IReadOnlyList<LauncherPreviewLine> Lines);

/// <summary>
/// The flow launcher: template list with search, category and recent filters;
/// typed inputs in definition order; a live voucher preview; atomic posting
/// through <see cref="PostingService.PostFlowAsync"/>; and repeat-last using the
/// run's stored template snapshot and inputs.
/// </summary>
public partial class FlowLauncherViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyList<FlowTemplate> _allTemplates = [];
    private IReadOnlyDictionary<Guid, Account> _accounts = new Dictionary<Guid, Account>();
    private HashSet<Guid> _recentTemplateIds = [];
    private BookSettings? _settings;
    private FlowTemplate? _postTemplate;
    private bool _loadingInputs;

    public FlowLauncherViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public ObservableCollection<FlowTemplate> Templates { get; } = [];

    public ObservableCollection<string> CategoryOptions { get; } = ["All categories"];

    public ObservableCollection<FlowInputRow> Inputs { get; } = [];

    public ObservableCollection<LauncherPreviewVoucher> PreviewVouchers { get; } = [];

    public ObservableCollection<FlowRunListItem> RecentRuns { get; } = [];

    /// <summary>All accounts, used only as the parent choices in the account editor.</summary>
    public IReadOnlyList<Account> AllAccounts =>
        _accounts.Values.OrderBy(account => account.Code, StringComparer.Ordinal).ToList();

    public event Action? DesignFlowRequested;

    public event Action<Guid>? EditFlowRequested;

    public event Action? ViewDaybookRequested;

    [ObservableProperty]
    public partial FlowTemplate? SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int CategoryIndex { get; set; }

    [ObservableProperty]
    public partial bool RecentOnly { get; set; }

    [ObservableProperty]
    public partial bool CanPost { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool ShowSuccess { get; set; }

    [ObservableProperty]
    public partial string SuccessText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WarningText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    public bool HasSelection => SelectedTemplate is not null;

    public bool HasInputs => Inputs.Count > 0;

    public bool HasRecentRuns => RecentRuns.Count > 0;

    public bool HasNoTemplates => _settings is not null && Templates.Count == 0;

    public string SelectedName => SelectedTemplate?.Name ?? "Choose a flow";

    public string SelectedCategory => SelectedTemplate?.Category ?? string.Empty;

    public string SelectedDescription => SelectedTemplate?.Description ?? string.Empty;

    public string SelectedStateText => SelectedTemplate switch
    {
        null => string.Empty,
        { IsActive: false } => "Inactive — duplicate or design a new flow to post",
        _ => "Active",
    };

    public bool CanEditSelection => SelectedTemplate is not null;

    partial void OnSelectedTemplateChanged(FlowTemplate? value)
    {
        ShowSuccess = false;
        _postTemplate = value;
        BuildInputs(value, null);
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedName));
        OnPropertyChanged(nameof(SelectedCategory));
        OnPropertyChanged(nameof(SelectedDescription));
        OnPropertyChanged(nameof(SelectedStateText));
        OnPropertyChanged(nameof(CanEditSelection));
        EditFlowCommand.NotifyCanExecuteChanged();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter(false);

    partial void OnCategoryIndexChanged(int value) => ApplyFilter(false);

    partial void OnRecentOnlyChanged(bool value) => ApplyFilter(false);

    public async Task LoadAsync()
    {
        ErrorText = string.Empty;
        WarningText = string.Empty;
        ShowSuccess = false;
        SuccessText = string.Empty;
        _loadingInputs = true;
        try
        {
            Inputs.Clear();
            PreviewVouchers.Clear();
        }
        finally
        {
            _loadingInputs = false;
        }

        var session = _shell.Session;
        if (session is null)
        {
            _settings = null;
            _accounts = new Dictionary<Guid, Account>();
            _allTemplates = [];
            Templates.Clear();
            RecentRuns.Clear();
            SelectedTemplate = null;
            ErrorText = "Open a book before launching a flow.";
            OnPropertyChanged(nameof(HasRecentRuns));
            OnPropertyChanged(nameof(HasNoTemplates));
            Recalculate();
            return;
        }

        _settings = session.Settings;
        var allAccounts = await new AccountRepository(session).GetAllAsync();
        _accounts = allAccounts.ToDictionary(account => account.Id);

        var runs = await new FlowRunRepository(session).GetRecentAsync(12);
        _recentTemplateIds = runs.Select(run => run.TemplateId).ToHashSet();
        RecentRuns.Clear();
        foreach (var run in runs)
        {
            RecentRuns.Add(run);
        }

        OnPropertyChanged(nameof(HasRecentRuns));
        _allTemplates = await new FlowTemplateRepository(session).ListAsync();

        CategoryOptions.Clear();
        CategoryOptions.Add("All categories");
        foreach (var category in _allTemplates
                     .Select(template => template.Category)
                     .Where(category => !string.IsNullOrWhiteSpace(category))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(category => category, StringComparer.OrdinalIgnoreCase))
        {
            CategoryOptions.Add(category);
        }

        // Re-apply the default selection after the collection is populated so the
        // combo shows "All categories" on the first visit.
        CategoryIndex = -1;
        CategoryIndex = 0;
        ApplyFilter(true);
    }

    public void SetInputAccount(FlowInputRow row, Account? account)
    {
        row.SetAccount(account);
        Recalculate();
    }

    /// <summary>Active posting accounts that satisfy the variable's constraints.</summary>
    public IReadOnlyList<Account> AvailableAccountsFor(FlowInputRow row) =>
        _accounts.Values
            .Where(account => AccountConstraintRules.Satisfies(
                account, row.Variable.AccountConstraint, _accounts))
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .ToList();

    /// <summary>Prefills a create-on-the-fly account with the variable's type and parent.</summary>
    public AccountDraft CreateAccountDraft(FlowInputRow row)
    {
        var constraint = row.Variable.AccountConstraint;
        var parentId = constraint?.ParentAccountId;
        var type = constraint?.AccountType
            ?? (parentId is Guid id && _accounts.TryGetValue(id, out var parent)
                ? parent.Type
                : AccountType.Asset);
        return new AccountDraft(null, parentId, string.Empty, string.Empty, type, false, null);
    }

    /// <summary>
    /// Structural checks for a newly created account. The account must also fit
    /// the variable's type/parent/leaf constraints.
    /// </summary>
    public IReadOnlyList<string> ValidateNewAccount(FlowInputRow row, AccountDraft draft)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(draft.Code))
            errors.Add("Enter an account code.");
        if (string.IsNullOrWhiteSpace(draft.Name))
            errors.Add("Enter an account name.");

        if (errors.Count > 0)
            return errors;

        if (_accounts.Values.Any(account =>
                string.Equals(account.Code, draft.Code.Trim(), StringComparison.Ordinal)))
        {
            errors.Add($"Account code '{draft.Code.Trim()}' already exists.");
        }

        var candidate = new Account(
            Guid.NewGuid(),
            draft.ParentId,
            draft.Code.Trim(),
            draft.Name.Trim(),
            draft.Type,
            draft.IsGroup,
            true,
            draft.Description);

        var accounts = _accounts.Values.Append(candidate).ToList();
        errors.AddRange(CoatTree.Validate(accounts));

        var dictionary = accounts.ToDictionary(account => account.Id);
        if (!AccountConstraintRules.Satisfies(candidate, row.Variable.AccountConstraint, dictionary))
        {
            errors.Add($"The account does not satisfy this variable's constraints ({row.ConstraintText}).");
        }

        return errors;
    }

    /// <summary>Creates the account and selects it in the form.</summary>
    public async Task<string?> CreateAccountForInputAsync(FlowInputRow row, AccountDraft draft)
    {
        var session = _shell.Session;
        if (session is null)
            return "Open a book before creating an account.";

        var errors = ValidateNewAccount(row, draft);
        if (errors.Count > 0)
            return string.Join("\n", errors);

        var account = new Account(
            Guid.NewGuid(),
            draft.ParentId,
            draft.Code.Trim(),
            draft.Name.Trim(),
            draft.Type,
            draft.IsGroup,
            true,
            string.IsNullOrWhiteSpace(draft.Description) ? null : draft.Description.Trim());

        await new AccountRepository(session).InsertAsync(account);
        var updated = new Dictionary<Guid, Account>(_accounts) { [account.Id] = account };
        _accounts = updated;
        row.SetAccount(account);
        Recalculate();
        return null;
    }

    public void ResetForAnotherPost()
    {
        ShowSuccess = false;
        SuccessText = string.Empty;
        BuildInputs(_postTemplate ?? SelectedTemplate, null);
        Recalculate();
    }

    [RelayCommand]
    private void DesignFlow() => DesignFlowRequested?.Invoke();

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void EditFlow()
    {
        if (SelectedTemplate is { } template)
        {
            EditFlowRequested?.Invoke(template.Id);
        }
    }

    [RelayCommand]
    private void ViewDaybook() => ViewDaybookRequested?.Invoke();

    [RelayCommand]
    private void PostAgain() => ResetForAnotherPost();

    [RelayCommand(CanExecute = nameof(CanPost))]
    private async Task PostAsync()
    {
        var session = _shell.Session;
        if (session is null || _postTemplate is null || _settings is null)
        {
            return;
        }

        Recalculate();
        if (!CanPost)
        {
            return;
        }

        var inputs = BuildInputsOnly(out _);
        if (inputs is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await new PostingService(session).PostFlowAsync(_postTemplate, inputs);
            if (!result.Success)
            {
                ErrorText = string.Join(" ", result.Errors);
                StatusText = "Nothing was posted. The flow run and all vouchers were rolled back.";
                return;
            }

            ErrorText = string.Empty;
            ShowSuccess = true;
            SuccessText = result.Vouchers.Count == 1
                ? $"Posted 1 voucher: {result.Vouchers[0].Number}."
                : $"Posted {result.Vouchers.Count} vouchers: {string.Join(", ", result.Vouchers.Select(voucher => voucher.Number))}.";
            StatusText = SuccessText;
        }
        catch (Exception error)
        {
            ErrorText = error.Message;
            StatusText = "Nothing was posted.";
        }
        finally
        {
            IsBusy = false;
            PostCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private async Task RepeatLastAsync()
    {
        var session = _shell.Session;
        if (session is null || SelectedTemplate is null)
        {
            return;
        }

        ErrorText = string.Empty;
        ShowSuccess = false;
        var run = await new FlowRunRepository(session).GetLastForTemplateAsync(SelectedTemplate.Id);
        if (run is null)
        {
            WarningText = "This template has no previous run to repeat.";
            return;
        }

        var snapshot = FlowTemplateSerializer.Deserialize(run.TemplateSnapshotJson);
        var inputs = FlowInputsSerializer.Deserialize(run.InputsJson);
        _postTemplate = snapshot;
        BuildInputs(snapshot, inputs);
        StatusText =
            $"Loaded the last run from {run.CreatedAt.LocalDateTime:g} with its saved template snapshot. " +
            "Posting uses the snapshot, not the current template definition.";
    }

    private void ApplyFilter(bool selectFirst)
    {
        var category = CategoryIndex > 0 && CategoryIndex < CategoryOptions.Count
            ? CategoryOptions[CategoryIndex]
            : null;

        var query = _allTemplates.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.Trim();
            query = query.Where(template =>
                template.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                template.Category.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (template.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (category is not null)
        {
            query = query.Where(template =>
                string.Equals(template.Category, category, StringComparison.OrdinalIgnoreCase));
        }

        if (RecentOnly)
        {
            query = query.Where(template => _recentTemplateIds.Contains(template.Id));
        }

        var filtered = query.ToList();
        Templates.Clear();
        foreach (var template in filtered)
        {
            Templates.Add(template);
        }

        var currentId = SelectedTemplate?.Id;
        var current = filtered.FirstOrDefault(template => template.Id == currentId);
        if (selectFirst || SelectedTemplate is null || current is null)
        {
            SelectedTemplate = filtered.FirstOrDefault(template => template.IsActive)
                ?? filtered.FirstOrDefault();
        }
        else if (!ReferenceEquals(current, SelectedTemplate))
        {
            SelectedTemplate = current;
        }

        OnPropertyChanged(nameof(HasNoTemplates));
    }

    private void BuildInputs(FlowTemplate? template, FlowInputs? saved)
    {
        _loadingInputs = true;
        try
        {
            foreach (var row in Inputs)
            {
                row.PropertyChanged -= OnInputChanged;
            }

            Inputs.Clear();
            if (template is not null && _settings is not null)
            {
                foreach (var variable in template.Variables)
                {
                    var row = new FlowInputRow(variable, _settings);
                    ApplySavedValue(row, saved);
                    ApplyDefaultValue(row);
                    row.PropertyChanged += OnInputChanged;
                    Inputs.Add(row);
                }
            }
        }
        finally
        {
            _loadingInputs = false;
        }

        OnPropertyChanged(nameof(HasInputs));
        Recalculate();
    }

    private void ApplySavedValue(FlowInputRow row, FlowInputs? saved)
    {
        if (saved is null || _settings is null)
        {
            return;
        }

        if (row.IsAccount &&
            saved.Accounts.TryGetValue(row.Key, out var accountId) &&
            _accounts.TryGetValue(accountId, out var account))
        {
            row.SetAccount(account);
        }

        if (row.IsText && saved.Texts.TryGetValue(row.Key, out var text))
        {
            row.TextValue = text;
        }

        if (row.IsDate && saved.Dates.TryGetValue(row.Key, out var date))
        {
            row.DateValue = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue));
        }

        if (row.IsMoney && saved.MoneyMinor.TryGetValue(row.Key, out var minor))
        {
            row.MoneyValue = new Money(minor, _settings.DecimalPlaces, _settings.Currency)
                .Format(CultureInfo.CurrentCulture);
        }
    }

    private void ApplyDefaultValue(FlowInputRow row)
    {
        if (_settings is null || row.Account is not null ||
            row.Variable.DefaultValue is not { } accountDefault ||
            !Guid.TryParse(accountDefault, out var defaultAccountId) ||
            !_accounts.TryGetValue(defaultAccountId, out var defaultAccount) ||
            !AccountConstraintRules.Satisfies(
                defaultAccount,
                row.Variable.AccountConstraint,
                _accounts))
        {
            return;
        }

        row.SetAccount(defaultAccount);
    }

    private void OnInputChanged(object? sender, PropertyChangedEventArgs args) => Recalculate();

    private void Recalculate()
    {
        if (_loadingInputs || _settings is null || _postTemplate is null)
        {
            PreviewVouchers.Clear();
            CanPost = false;
            PostCommand.NotifyCanExecuteChanged();
            return;
        }

        var inputs = BuildInputsOnly(out var inputErrors);
        var errors = new List<string>(inputErrors);
        var warnings = new List<string>();

        if (!_postTemplate.IsActive)
        {
            errors.Add("This template is inactive. Duplicate it in the designer to post again.");
        }

        var validation = FlowTemplateValidator.Validate(_postTemplate, _accounts, _settings);
        errors.AddRange(validation.Errors);
        warnings.AddRange(validation.Warnings);

        FlowResolutionResult? resolution = null;
        if (inputs is not null)
        {
            resolution = FlowResolver.Resolve(_postTemplate, inputs, _accounts, _settings);
            errors.AddRange(resolution.Errors);
        }

        PreviewVouchers.Clear();
        if (resolution is not null)
        {
            var stepNumber = 0;
            foreach (var draft in resolution.Vouchers)
            {
                stepNumber++;
                var totals = VoucherDraftFactory.Totals(draft.Lines);
                var lines = draft.Lines
                    .Select(line =>
                    {
                        var account = _accounts.TryGetValue(line.AccountId, out var found)
                            ? $"{found.Code} {found.Name}"
                            : "(unknown account)";
                        return new LauncherPreviewLine(
                            account,
                            line.AmountMinor < 0 ? "Dr" : "Cr",
                            FormatMinor(Math.Abs(line.AmountMinor)),
                            line.Memo ?? string.Empty);
                    })
                    .ToList();

                PreviewVouchers.Add(new LauncherPreviewVoucher(
                    $"Voucher {stepNumber} — {draft.Type}",
                    draft.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                    draft.Narration ?? string.Empty,
                    draft.Reference ?? string.Empty,
                    FormatMinor(totals.DebitMinor),
                    FormatMinor(totals.CreditMinor),
                    totals.DifferenceMinor == 0 ? "Balanced" : "Not balanced",
                    lines));
            }
        }

        var distinctErrors = errors
            .Where(error => !string.IsNullOrWhiteSpace(error))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        ErrorText = string.Join("  ", distinctErrors);
        WarningText = string.Join("  ", warnings.Distinct(StringComparer.Ordinal));

        CanPost = distinctErrors.Count == 0 &&
                  resolution is { Errors.Count: 0, Vouchers.Count: > 0 };
        PostCommand.NotifyCanExecuteChanged();

        if (CanPost)
        {
            var debit = resolution!.Vouchers.Sum(draft => VoucherDraftFactory.Totals(draft.Lines).DebitMinor);
            var credit = resolution.Vouchers.Sum(draft => VoucherDraftFactory.Totals(draft.Lines).CreditMinor);
            StatusText =
                $"{resolution.Vouchers.Count} voucher(s) ready — Dr {FormatMinor(debit)} / Cr {FormatMinor(credit)}.";
        }
        else if (distinctErrors.Count == 0)
        {
            StatusText = "Choose a template and fill the required inputs.";
        }
        else
        {
            StatusText = "Post is disabled until every required input is valid and every step balances.";
        }
    }

    private FlowInputs? BuildInputsOnly(out List<string> errors)
    {
        errors = [];
        if (_settings is null)
        {
            return null;
        }

        var accounts = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var dates = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var money = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var row in Inputs)
        {
            switch (row.Variable.Type)
            {
                case FlowVariableType.Account:
                    if (row.AccountId is { } accountId)
                    {
                        accounts[row.Key] = accountId;
                    }
                    else if (row.Required)
                    {
                        errors.Add($"{row.Label}: choose an account.");
                    }

                    break;

                case FlowVariableType.Text:
                    if (row.Required && string.IsNullOrWhiteSpace(row.TextValue))
                    {
                        errors.Add($"{row.Label}: enter a value.");
                    }

                    texts[row.Key] = row.TextValue ?? string.Empty;
                    break;

                case FlowVariableType.Date:
                    dates[row.Key] = DateOnly.FromDateTime(row.DateValue.Date);
                    break;

                case FlowVariableType.Money:
                    if (!OpeningBalanceAmount.TryParseMinor(
                            row.MoneyValue,
                            _settings.DecimalPlaces,
                            CultureInfo.CurrentCulture,
                            out var minor) ||
                        minor <= 0)
                    {
                        if (row.Required || !string.IsNullOrWhiteSpace(row.MoneyValue))
                        {
                            errors.Add($"{row.Label}: enter a positive amount.");
                        }
                    }
                    else
                    {
                        money[row.Key] = minor;
                    }

                    break;
            }
        }

        return new FlowInputs(accounts, texts, dates, money);
    }

    private string FormatMinor(long minor) =>
        _settings is null
            ? minor.ToString(CultureInfo.CurrentCulture)
            : new Money(minor, _settings.DecimalPlaces, _settings.Currency).Format(CultureInfo.CurrentCulture);
}
