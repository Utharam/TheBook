using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Core.Flow;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One editable variable row in the designer.</summary>
public sealed partial class FlowVariableRow : ObservableObject
{
    public static IReadOnlyList<string> TypeLabels { get; } =
        ["Account", "Text", "Date", "Money"];

    public static IReadOnlyList<string> AccountTypeLabels { get; } =
        ["Any type", "Asset", "Liability", "Equity", "Revenue", "Expense"];

    public FlowVariableRow()
    {
        LeafOnly = true;
        ActiveOnly = true;
    }

    public FlowVariableRow(FlowVariable variable) : this()
    {
        Key = variable.Key;
        Label = variable.Label;
        TypeIndex = (int)variable.Type;
        Required = variable.Required;
        DefaultValue = variable.DefaultValue ?? string.Empty;

        if (variable.AccountConstraint is { } constraint)
        {
            AccountTypeIndex = constraint.AccountType is { } type ? (int)type + 1 : 0;
            ParentAccountId = constraint.ParentAccountId;
            LeafOnly = constraint.LeafOnly;
            ActiveOnly = constraint.ActiveOnly;
        }
    }

    [ObservableProperty]
    public partial string Key { get; set; } = "variable";

    [ObservableProperty]
    public partial string Label { get; set; } = "Variable";

    [ObservableProperty]
    public partial int TypeIndex { get; set; }

    [ObservableProperty]
    public partial bool Required { get; set; } = true;

    [ObservableProperty]
    public partial string DefaultValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int AccountTypeIndex { get; set; }

    [ObservableProperty]
    public partial bool LeafOnly { get; set; }

    [ObservableProperty]
    public partial bool ActiveOnly { get; set; }

    public Guid? ParentAccountId { get; private set; }

    public string ParentAccountLabel { get; private set; } = "(no parent constraint)";

    public FlowVariableType Type =>
        Enum.IsDefined((FlowVariableType)TypeIndex)
            ? (FlowVariableType)TypeIndex
            : FlowVariableType.Text;

    public bool IsAccount => Type == FlowVariableType.Account;

    partial void OnTypeIndexChanged(int value) =>
        OnPropertyChanged(nameof(IsAccount));

    public void SetParentAccount(Account? account)
    {
        ParentAccountId = account?.Id;
        ParentAccountLabel = account is null
            ? "(no parent constraint)"
            : $"{account.Code} {account.Name}";
        OnPropertyChanged(nameof(ParentAccountId));
        OnPropertyChanged(nameof(ParentAccountLabel));
    }

    public FlowVariable ToVariable()
    {
        AccountConstraint? constraint = null;
        if (Type == FlowVariableType.Account)
        {
            constraint = new AccountConstraint(
                AccountTypeIndex > 0 ? (AccountType)(AccountTypeIndex - 1) : null,
                ParentAccountId,
                LeafOnly,
                ActiveOnly);
        }

        var key = Key.Trim();
        return new FlowVariable(
            key,
            string.IsNullOrWhiteSpace(Label) ? key : Label.Trim(),
            Type,
            Required,
            string.IsNullOrWhiteSpace(DefaultValue) ? null : DefaultValue.Trim(),
            constraint);
    }
}

/// <summary>One editable leg in a designer step.</summary>
public sealed partial class FlowLegRow : ObservableObject
{
    public static IReadOnlyList<string> AccountModeLabels { get; } = ["Fixed account", "Account variable"];
    public static IReadOnlyList<string> AmountModeLabels { get; } = ["Money variable", "Fixed amount"];

    public FlowLegRow()
    {
    }

    public FlowLegRow(FlowLine line, BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (line.Account.FixedAccountId is { } fixedAccountId)
        {
            FixedAccountId = fixedAccountId;
            FixedAccountLabel = fixedAccountId.ToString("N");
            AccountModeIndex = 0;
        }
        else
        {
            AccountModeIndex = 1;
            AccountVariableKey = line.Account.VariableKey ?? string.Empty;
        }

        SideIndex = line.Side == DebitCredit.Credit ? 1 : 0;

        if (line.Amount.FixedMinorUnits is { } fixedMinor)
        {
            AmountModeIndex = 1;
            FixedAmountInput = new Money(fixedMinor, settings.DecimalPlaces, settings.Currency)
                .Format(CultureInfo.CurrentCulture);
        }
        else
        {
            AmountModeIndex = 0;
            AmountVariableKey = line.Amount.VariableKey ?? string.Empty;
        }

        Memo = line.Memo ?? string.Empty;
    }

    [ObservableProperty]
    public partial int AccountModeIndex { get; set; }

    [ObservableProperty]
    public partial string AccountVariableKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SideIndex { get; set; }

    [ObservableProperty]
    public partial int AmountModeIndex { get; set; }

    [ObservableProperty]
    public partial string AmountVariableKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FixedAmountInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Memo { get; set; } = string.Empty;

    public bool IsFixedAccount => AccountModeIndex == 0;

    public bool IsVariableAccount => AccountModeIndex == 1;

    public bool IsVariableAmount => AmountModeIndex == 0;

    public bool IsFixedAmount => AmountModeIndex == 1;

    public Guid? FixedAccountId { get; private set; }

    public string FixedAccountLabel { get; private set; } = "(choose account)";

    partial void OnAccountModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsFixedAccount));
        OnPropertyChanged(nameof(IsVariableAccount));
    }

    partial void OnAmountModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsVariableAmount));
        OnPropertyChanged(nameof(IsFixedAmount));
    }

    [ObservableProperty]
    public partial IReadOnlyList<string> TokenKeys { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> AccountVariableKeys { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> MoneyVariableKeys { get; set; } = [];

    public void SetFixedAccount(Account? account)
    {
        FixedAccountId = account?.Id;
        FixedAccountLabel = account is null
            ? "(choose account)"
            : $"{account.Code} {account.Name}";
        OnPropertyChanged(nameof(FixedAccountId));
        OnPropertyChanged(nameof(FixedAccountLabel));
    }

    public FlowLine ToLine(BookSettings settings)
    {
        var account = AccountModeIndex == 1
            ? FlowAccountBinding.Variable(AccountVariableKey.Trim())
            : new FlowAccountBinding(FixedAccountId, null);

        var amount = AmountModeIndex == 1
            ? FlowAmountBinding.Fixed(
                OpeningBalanceAmount.TryParseMinor(
                    FixedAmountInput,
                    settings.DecimalPlaces,
                    CultureInfo.CurrentCulture,
                    out var minor)
                    ? minor
                    : 0)
            : FlowAmountBinding.Variable(AmountVariableKey.Trim());

        return new FlowLine(
            account,
            SideIndex == 1 ? DebitCredit.Credit : DebitCredit.Debit,
            amount,
            string.IsNullOrWhiteSpace(Memo) ? null : Memo.Trim());
    }
}

/// <summary>One editable step: voucher type, date binding, token templates, and legs.</summary>
public sealed partial class FlowStepRow : ObservableObject
{
    public static IReadOnlyList<string> TypeLabels { get; } =
        ["Journal", "Receipt", "Payment", "Contra", "Sales", "Purchase"];

    private static readonly VoucherType[] Types =
    [
        VoucherType.Journal,
        VoucherType.Receipt,
        VoucherType.Payment,
        VoucherType.Contra,
        VoucherType.Sales,
        VoucherType.Purchase,
    ];

    public FlowStepRow()
    {
    }

    public FlowStepRow(FlowStep step, BookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        TypeIndex = Math.Max(0, Array.IndexOf(Types, step.Type));
        DateVariableKey = step.Date.VariableKey;
        Narration = step.Narration ?? string.Empty;
        Reference = step.Reference ?? string.Empty;
        foreach (var line in step.Lines)
        {
            Lines.Add(new FlowLegRow(line, settings));
        }
    }

    public ObservableCollection<FlowLegRow> Lines { get; } = [];

    [ObservableProperty]
    public partial int TypeIndex { get; set; }

    [ObservableProperty]
    public partial string DateVariableKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Narration { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Reference { get; set; } = string.Empty;

    public VoucherType Type => Types[Math.Clamp(TypeIndex, 0, Types.Length - 1)];

    [ObservableProperty]
    public partial IReadOnlyList<string> DateVariableKeys { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> TokenKeys { get; set; } = [];

    public FlowStep ToStep(BookSettings settings) => new(
        Type,
        new FlowDateBinding(DateVariableKey.Trim()),
        string.IsNullOrWhiteSpace(Narration) ? null : Narration.Trim(),
        string.IsNullOrWhiteSpace(Reference) ? null : Reference.Trim(),
        Lines.Select(line => line.ToLine(settings)).ToList());
}

/// <summary>A line in the designer's sample preview.</summary>
public sealed record DesignerPreviewLine(string AccountLabel, string SideText, string AmountText, string Memo);

/// <summary>One preview voucher with its legend and Dr/Cr totals.</summary>
public sealed record DesignerPreviewVoucher(
    string Header,
    string DateText,
    string Narration,
    string Reference,
    string DebitText,
    string CreditText,
    string BalanceText,
    IReadOnlyList<DesignerPreviewLine> Lines);

/// <summary>
/// The flow designer state. Variables, steps, and legs are editable rows; the
/// template is rebuilt from them, validated with <see cref="FlowTemplateValidator"/>,
/// and previewed with sample values. Saving goes through
/// <see cref="FlowTemplateRepository"/>; editing never touches posted vouchers.
/// </summary>
public partial class FlowDesignerViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyDictionary<Guid, Account> _accounts = new Dictionary<Guid, Account>();
    private BookSettings? _settings;
    private Guid _templateId = Guid.NewGuid();
    private bool _existing;
    private bool _loading;
    private FlowTemplate? _template;

    /// <summary>True when the designer holds changes not yet saved as a template.</summary>
    public bool IsDirty { get; private set; }

    public FlowDesignerViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public ObservableCollection<FlowVariableRow> Variables { get; } = [];

    public ObservableCollection<FlowStepRow> Steps { get; } = [];

    public ObservableCollection<DesignerPreviewVoucher> Preview { get; } = [];

    public ObservableCollection<string> ValidationErrors { get; } = [];

    public ObservableCollection<string> ValidationWarnings { get; } = [];

    public IReadOnlyList<Account> SelectableAccounts { get; private set; } = [];

    public IReadOnlyList<Account> GroupAccounts { get; private set; } = [];

    public FlowTemplate? Template => _template;

    public IReadOnlyList<string> VariableKeys =>
        Variables.Select(variable => variable.Key.Trim())
            .Where(key => key.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    [ObservableProperty]
    public partial string Name { get; set; } = "New flow";

    [ObservableProperty]
    public partial string Category { get; set; } = "General";

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsActive { get; set; } = true;

    partial void OnNameChanged(string value)
    {
        MarkDirty();
        Rebuild();
    }

    partial void OnCategoryChanged(string value)
    {
        MarkDirty();
        Rebuild();
    }

    partial void OnDescriptionChanged(string value)
    {
        MarkDirty();
        Rebuild();
    }

    partial void OnIsActiveChanged(bool value)
    {
        MarkDirty();
        Rebuild();
    }

    private void MarkDirty()
    {
        if (!_loading)
        {
            IsDirty = true;
        }
    }

    [ObservableProperty]
    public partial FlowVariableRow? SelectedVariable { get; set; }

    [ObservableProperty]
    public partial FlowStepRow? SelectedStep { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PreviewStatusText { get; set; } = string.Empty;

    public bool IsExisting => _existing;

    public event Action? Saved;

    /// <summary>Loads a new template, or the requested existing template for editing.</summary>
    public async Task OpenAsync(Guid? templateId = null)
    {
        ResetRows();
        StatusText = string.Empty;
        ErrorText = string.Empty;
        _existing = false;
        _templateId = Guid.NewGuid();
        Name = "New flow";
        Category = "General";
        Description = string.Empty;
        IsActive = true;

        var session = _shell.Session;
        if (session is null)
        {
            _accounts = new Dictionary<Guid, Account>();
            _settings = null;
            SelectableAccounts = [];
            GroupAccounts = [];
            ErrorText = "Open a book before designing a flow.";
            IsDirty = false;
            Rebuild();
            return;
        }

        _settings = session.Settings;
        var allAccounts = await new AccountRepository(session).GetAllAsync();
        _accounts = allAccounts.ToDictionary(account => account.Id);
        SelectableAccounts = allAccounts
            .Where(account => !account.IsGroup && account.IsActive)
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .ToList();
        GroupAccounts = allAccounts
            .Where(account => account.IsGroup && account.IsActive)
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .ToList();

        if (templateId is Guid id)
        {
            var template = await new FlowTemplateRepository(session).GetAsync(id);
            if (template is null)
            {
                IsDirty = false;
                Rebuild();
                ErrorText = "The flow template was not found in this book.";
                return;
            }

            Populate(template);
        }
        else
        {
            AddStepInternal();
        }

        Rebuild();
        IsDirty = false;
    }

    public void SetFixedAccount(FlowLegRow leg, Account? account)
    {
        leg.SetFixedAccount(account);
        Rebuild();
    }

    public void SetParentAccount(FlowVariableRow variable, Account? account)
    {
        variable.SetParentAccount(account);
        Rebuild();
    }

    public void RemoveVariable(FlowVariableRow variable)
    {
        Detach(variable);
        Variables.Remove(variable);
        if (ReferenceEquals(SelectedVariable, variable))
        {
            SelectedVariable = Variables.FirstOrDefault();
        }

        Rebuild();
    }

    public void RemoveStep(FlowStepRow step)
    {
        Detach(step);
        Steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step))
        {
            SelectedStep = Steps.FirstOrDefault();
        }

        Rebuild();
    }

    public void RemoveLeg(FlowStepRow step, FlowLegRow leg)
    {
        if (step.Lines.Remove(leg))
        {
            Detach(leg);
            Rebuild();
        }
    }

    [RelayCommand]
    private void AddVariable()
    {
        var index = 1;
        string key;
        do
        {
            key = $"var{index}";
            index++;
        }
        while (Variables.Any(variable =>
            string.Equals(variable.Key, key, StringComparison.OrdinalIgnoreCase)));

        var row = new FlowVariableRow
        {
            Key = key,
            Label = $"Variable {index - 1}",
            TypeIndex = (int)FlowVariableType.Text,
        };
        Attach(row);
        Variables.Add(row);
        SelectedVariable = row;
        Rebuild();
    }

    [RelayCommand]
    private void AddStep()
    {
        AddStepInternal();
        Rebuild();
    }

    [RelayCommand]
    private void AddLeg(FlowStepRow? step)
    {
        var target = step ?? SelectedStep;
        if (target is null)
        {
            return;
        }

        var row = new FlowLegRow
        {
            AccountModeIndex = 1,
            SideIndex = target.Lines.Count % 2 == 0 ? 0 : 1,
            AmountModeIndex = 0,
        };
        Attach(row);
        target.Lines.Add(row);
        SelectedStep = target;
        Rebuild();
    }

    [RelayCommand]
    private void Validate()
    {
        Rebuild();
        var result = ValidateNow();
        StatusText = result.Errors.Count == 0
            ? "The template is valid. Sample-value warnings, if any, do not block saving."
            : $"Fix {result.Errors.Count} validation error(s) before saving.";
        ErrorText = string.Join("\n", result.Errors);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var session = _shell.Session;
        if (session is null || _settings is null)
        {
            ErrorText = "Open a book before saving a flow.";
            return;
        }

        Rebuild();
        var validation = ValidateNow();
        if (validation.Errors.Count > 0)
        {
            ErrorText = string.Join("\n", validation.Errors);
            StatusText = "Nothing was saved: fix the validation errors first.";
            return;
        }

        ErrorText = string.Empty;
        await new FlowTemplateRepository(session).SaveAsync(Template!);
        _existing = true;
        OnPropertyChanged(nameof(IsExisting));
        IsDirty = false;
        StatusText = "Flow saved. Past runs and vouchers are unchanged.";
        Saved?.Invoke();
    }

    [RelayCommand]
    private async Task DuplicateAsync()
    {
        var session = _shell.Session;
        if (session is null || _settings is null)
        {
            ErrorText = "Open a book before duplicating a flow.";
            return;
        }

        Rebuild();
        var validation = ValidateNow();
        if (validation.Errors.Count > 0)
        {
            ErrorText = string.Join("\n", validation.Errors);
            return;
        }

        var copy = Template! with
        {
            Id = Guid.NewGuid(),
            Name = $"{Template!.Name} (copy)",
            IsActive = true,
        };
        await new FlowTemplateRepository(session).SaveAsync(copy);
        _templateId = copy.Id;
        Name = copy.Name;
        IsActive = true;
        _existing = true;
        Rebuild();
        OnPropertyChanged(nameof(IsExisting));
        IsDirty = false;
        StatusText = "Duplicated as a separate template. Editing the copy never rewrites past runs.";
    }

    [RelayCommand]
    private async Task DeactivateAsync()
    {
        var session = _shell.Session;
        if (session is null || !_existing)
        {
            ErrorText = "Save the template before deactivating it.";
            return;
        }

        await new FlowTemplateRepository(session).DeactivateAsync(_templateId);
        IsActive = false;
        Rebuild();
        IsDirty = false;
        StatusText = "Flow deactivated. It stays visible in the launcher but cannot be posted.";
    }

    private void Populate(FlowTemplate template)
    {
        _loading = true;
        try
        {
            _templateId = template.Id;
            _existing = true;
            Name = template.Name;
            Category = template.Category;
            Description = template.Description ?? string.Empty;
            IsActive = template.IsActive;

            foreach (var variable in template.Variables)
            {
                var row = new FlowVariableRow(variable);
                if (row.ParentAccountId is Guid parentId && _accounts.TryGetValue(parentId, out var parent))
                {
                    row.SetParentAccount(parent);
                }

                Attach(row);
                Variables.Add(row);
            }

            foreach (var step in template.Steps)
            {
                var row = new FlowStepRow(step, _settings!);
                Attach(row);
                foreach (var leg in row.Lines)
                {
                    if (leg.FixedAccountId is Guid accountId && _accounts.TryGetValue(accountId, out var account))
                    {
                        leg.SetFixedAccount(account);
                    }

                    Attach(leg);
                }

                Steps.Add(row);
            }

            SelectedVariable = Variables.FirstOrDefault();
            SelectedStep = Steps.FirstOrDefault();
        }
        finally
        {
            _loading = false;
        }
    }

    private void AddStepInternal()
    {
        var step = new FlowStepRow
        {
            DateVariableKey = Variables.FirstOrDefault(variable => variable.Type == FlowVariableType.Date)?.Key ?? string.Empty,
        };
        step.Lines.Add(new FlowLegRow { AccountModeIndex = 1, SideIndex = 0, AmountModeIndex = 0 });
        step.Lines.Add(new FlowLegRow { AccountModeIndex = 1, SideIndex = 1, AmountModeIndex = 0 });
        Attach(step);
        foreach (var leg in step.Lines)
        {
            Attach(leg);
        }

        Steps.Add(step);
        SelectedStep = step;
    }

    private FlowValidationResult ValidateNow()
    {
        ValidationErrors.Clear();
        ValidationWarnings.Clear();

        if (_settings is null)
        {
            ValidationErrors.Add("Open a book before validating a flow.");
            return new FlowValidationResult(ValidationErrors, ValidationWarnings);
        }

        var result = FlowTemplateValidator.Validate(Template!, _accounts, _settings);
        foreach (var error in result.Errors)
        {
            ValidationErrors.Add(error);
        }

        foreach (var warning in result.Warnings)
        {
            ValidationWarnings.Add(warning);
        }

        return result;
    }

    private void Rebuild()
    {
        if (_loading)
        {
            return;
        }

        if (_settings is not null)
        {
            IsDirty = true;
        }

        if (_settings is null)
        {
            _template = null;
            Preview.Clear();
            PreviewStatusText = string.Empty;
            OnPropertyChanged(nameof(Template));
            OnPropertyChanged(nameof(VariableKeys));
            return;
        }

        _loading = true;
        try
        {
            var dateKeys = Variables
                .Where(variable => variable.Type == FlowVariableType.Date)
                .Select(variable => variable.Key.Trim())
                .Where(key => key.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var accountKeys = Variables
                .Where(variable => variable.Type == FlowVariableType.Account)
                .Select(variable => variable.Key.Trim())
                .Where(key => key.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var moneyKeys = Variables
                .Where(variable => variable.Type == FlowVariableType.Money)
                .Select(variable => variable.Key.Trim())
                .Where(key => key.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var tokenKeys = VariableKeys;

            foreach (var step in Steps)
            {
                step.DateVariableKeys = dateKeys;
                step.TokenKeys = tokenKeys;
                foreach (var leg in step.Lines)
                {
                    leg.TokenKeys = tokenKeys;
                    leg.AccountVariableKeys = accountKeys;
                    leg.MoneyVariableKeys = moneyKeys;
                }
            }

            _template = new FlowTemplate(
                Version: 1,
                Id: _templateId,
                Name: string.IsNullOrWhiteSpace(Name) ? "Untitled flow" : Name.Trim(),
                Category: string.IsNullOrWhiteSpace(Category) ? "General" : Category.Trim(),
                Description: string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                Variables: Variables.Select(variable => variable.ToVariable()).ToList(),
                Steps: Steps.Select(step => step.ToStep(_settings!)).ToList(),
                IsActive: IsActive);

            OnPropertyChanged(nameof(Template));
            OnPropertyChanged(nameof(VariableKeys));

            RebuildPreview();
            ValidateNow();
            ErrorText = string.Empty;
        }
        finally
        {
            _loading = false;
        }
    }

    private void RebuildPreview()
    {
        Preview.Clear();
        if (_settings is null || _template is null)
        {
            PreviewStatusText = string.Empty;
            return;
        }

        var preview = FlowPreview.Build(_template, _accounts, _settings);
        foreach (var step in preview.Steps)
        {
            var lines = step.Draft.Lines
                .Select(line =>
                {
                    var account = _accounts.TryGetValue(line.AccountId, out var found)
                        ? $"{found.Code} {found.Name}"
                        : "(unknown account)";
                    return new DesignerPreviewLine(
                        account,
                        line.AmountMinor < 0 ? "Dr" : "Cr",
                        FormatMinor(Math.Abs(line.AmountMinor)),
                        line.Memo ?? string.Empty);
                })
                .ToList();

            Preview.Add(new DesignerPreviewVoucher(
                $"Step {step.StepNumber} — {step.Draft.Type}",
                step.Draft.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                step.Draft.Narration ?? string.Empty,
                step.Draft.Reference ?? string.Empty,
                FormatMinor(step.DebitMinor),
                FormatMinor(step.CreditMinor),
                step.IsBalanced ? "Balanced" : "Not balanced",
                lines));
        }

        var warnings = preview.Errors.Count > 0
            ? string.Join(" ", preview.Errors)
            : preview.IsBalanced
                ? $"Sample preview balances. Dr {FormatMinor(preview.DebitTotalMinor)} / Cr {FormatMinor(preview.CreditTotalMinor)}."
                : string.Join(" ", preview.Warnings);
        PreviewStatusText = warnings;
    }

    private string FormatMinor(long minor) =>
        _settings is null
            ? minor.ToString(CultureInfo.CurrentCulture)
            : new Money(minor, _settings.DecimalPlaces, _settings.Currency).Format(CultureInfo.CurrentCulture);

    private void Attach(FlowVariableRow row) => row.PropertyChanged += OnRowChanged;

    private void Attach(FlowStepRow row) => row.PropertyChanged += OnRowChanged;

    private void Attach(FlowLegRow row) => row.PropertyChanged += OnRowChanged;

    private void Detach(FlowVariableRow row) => row.PropertyChanged -= OnRowChanged;

    private void Detach(FlowStepRow row)
    {
        row.PropertyChanged -= OnRowChanged;
        foreach (var leg in row.Lines)
        {
            Detach(leg);
        }
    }

    private void Detach(FlowLegRow row) => row.PropertyChanged -= OnRowChanged;

    private void OnRowChanged(object? sender, PropertyChangedEventArgs args)
    {
        MarkDirty();
        Rebuild();
    }

    private void ResetRows()
    {
        foreach (var row in Variables)
        {
            Detach(row);
        }

        foreach (var step in Steps)
        {
            Detach(step);
        }

        Variables.Clear();
        Steps.Clear();
        Preview.Clear();
        ValidationErrors.Clear();
        ValidationWarnings.Clear();
        SelectedVariable = null;
        SelectedStep = null;
        _template = null;
        PreviewStatusText = string.Empty;
    }
}
