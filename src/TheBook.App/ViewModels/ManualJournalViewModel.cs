using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;

namespace TheBook_App.ViewModels;

/// <summary>One account offered by the inline picker, with group and live balance.</summary>
public sealed record AccountChoice(
    Account Account,
    string Label,
    string GroupName,
    string BalanceText)
{
    public string Code => Account.Code;

    public string Name => Account.Name;

    public override string ToString() => Label;
}

/// <summary>
/// One manual journal entry line. The account is set through the inline
/// picker; the side and amount stay in the natural Dr/Cr presentation the
/// user sees, and <see cref="VoucherDraftFactory"/> produces the signed line.
/// </summary>
public sealed partial class JournalLineRow : ObservableObject
{
    private Account? _account;

    public Guid? AccountId => _account?.Id;

    public string AccountLabel => _account is null ? string.Empty : $"{_account.Code} {_account.Name}";

    /// <summary>The posting-account choices shared by every row of this draft.</summary>
    public IReadOnlyList<AccountChoice> Choices { get; init; } = [];

    public override string ToString() =>
        string.IsNullOrEmpty(AccountLabel)
            ? $"{(SideIndex == 0 ? "Debit" : "Credit")} · {AmountInput}"
            : $"{AccountLabel} · {(SideIndex == 0 ? "Debit" : "Credit")} · {AmountInput}";

    /// <summary>Sets the picked account and refreshes the row's label.</summary>
    public void SetAccount(Account? account)
    {
        _account = account;
        OnPropertyChanged(nameof(AccountId));
        OnPropertyChanged(nameof(AccountLabel));
    }

    /// <summary>0 = debit, 1 = credit, mirrored by the row's ComboBox.</summary>
    [ObservableProperty]
    public partial int SideIndex { get; set; }

    public DebitCredit Side => SideIndex == 0 ? DebitCredit.Debit : DebitCredit.Credit;

    [ObservableProperty]
    public partial string AmountInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Memo { get; set; } = string.Empty;
}

/// <summary>The read-only preview of one drafted line, with natural amounts.</summary>
public sealed record JournalPreviewRow(string AccountLabel, string SideText, string AmountText, string Memo);

/// <summary>
/// A request to open the New entry page with an initial voucher type and,
/// optionally, the id of a voucher to duplicate. The shell navigates with
/// this record (for example <c>new ManualEntryRequest(VoucherType.Receipt)</c>
/// or <see cref="ForDuplicate"/>); a bare <see cref="VoucherType"/> and a bare
/// duplicate <see cref="Guid"/> are also accepted by the page. Duplicating
/// always opens as a Journal, whatever type the request carries.
/// </summary>
public sealed record ManualEntryRequest(
    VoucherType Type = VoucherType.Journal,
    Guid? DuplicateOfId = null)
{
    /// <summary>Opens a blank entry of the given type.</summary>
    public static ManualEntryRequest ForType(VoucherType type) => new(type);

    /// <summary>Opens a copy of the given voucher, as a Journal.</summary>
    public static ManualEntryRequest ForDuplicate(Guid voucherId) =>
        new(VoucherType.Journal, voucherId);
}

/// <summary>
/// The New entry editor. Lines are converted into signed drafts
/// (debit negative, credit positive) through <see cref="VoucherDraftFactory"/>
/// and posted with the selected <see cref="SelectedType"/> (Journal, Receipt,
/// Payment, Contra, Sales or Purchase). Sales and Purchase post as plain
/// accounting vouchers here — no inventory or GST lines. Opening vouchers go
/// through the opening balance flow, and <see cref="PostingService"/> refuses
/// them here. Duplicating a voucher always opens as a Journal.
/// </summary>
public partial class ManualJournalViewModel : ObservableObject
{
    private static readonly VoucherType[] EntryTypes =
    [
        VoucherType.Journal,
        VoucherType.Receipt,
        VoucherType.Payment,
        VoucherType.Contra,
        VoucherType.Sales,
        VoucherType.Purchase,
    ];

    private static readonly Dictionary<string, DateOnly> LastEntryDates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ShellViewModel _shell;
    private readonly HashSet<JournalLineRow> _touchedRows = [];
    private IReadOnlyDictionary<Guid, Account> _accounts = new Dictionary<Guid, Account>();
    private BookSettings? _settings;
    private bool _loading;
    private bool _showAllLineErrors;
    private bool _isDirty;
    private IReadOnlyList<AccountChoice> _accountChoices = [];

    /// <summary>Posting accounts (code, name, group, live balance) for the inline picker.</summary>
    public IReadOnlyList<AccountChoice> AccountChoices
    {
        get => _accountChoices;
        private set
        {
            _accountChoices = value;
            OnPropertyChanged();
        }
    }

    /// <summary>True once the user changed this draft (or duplicated a voucher into it).</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (_isDirty == value)
            {
                return;
            }

            _isDirty = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Raised after a voucher was posted; the page navigates to its detail.</summary>
    public event Action<Voucher>? Posted;

    public ManualJournalViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public ObservableCollection<JournalLineRow> Lines { get; } = [];

    public ObservableCollection<JournalPreviewRow> Preview { get; } = [];

    /// <summary>Active posting accounts offered by the account picker.</summary>
    public IReadOnlyList<Account> PostingAccounts { get; private set; } = [];

    /// <summary>The voucher types the type selector offers; Journal first, so it is the default.</summary>
    public IReadOnlyList<VoucherType> AvailableTypes { get; } = EntryTypes;

    /// <summary>The type this entry will post as. Unsupported types fall back to Journal.</summary>
    [ObservableProperty]
    public partial VoucherType SelectedType { get; set; } = VoucherType.Journal;

    /// <summary>Display name of the selected type, shown next to the page title.</summary>
    public string SelectedTypeLabel => SelectedType.ToString();

    /// <summary>Page title for the draft editor.</summary>
    public string HeaderTitle => $"New {SelectedTypeLabel}";

    partial void OnSelectedTypeChanged(VoucherType value)
    {
        if (!IsAvailableEntryType(value))
        {
            SelectedType = VoucherType.Journal;
            return;
        }

        OnPropertyChanged(nameof(SelectedTypeLabel));
        OnPropertyChanged(nameof(HeaderTitle));
        MarkDirtyIfReady();
        Recalculate();
    }

    [ObservableProperty]
    public partial DateTimeOffset Date { get; set; } = DateTimeOffset.Now;

    partial void OnDateChanged(DateTimeOffset value)
    {
        MarkDirtyIfReady();
        Recalculate();
    }

    [ObservableProperty]
    public partial string Narration { get; set; } = string.Empty;

    partial void OnNarrationChanged(string value) => MarkDirtyIfReady();

    [ObservableProperty]
    public partial string Reference { get; set; } = string.Empty;

    partial void OnReferenceChanged(string value) => MarkDirtyIfReady();

    [ObservableProperty]
    public partial string DrTotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CrTotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DifferenceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanPost { get; set; }

    /// <summary>
    /// Loads a blank Journal editor, or pre-fills it from the voucher being
    /// duplicated (duplicates always open as a Journal). Kept so existing
    /// callers passing a duplicate id keep compiling.
    /// </summary>
    public Task OpenAsync(Guid? duplicateOfId = null) =>
        OpenCoreAsync(duplicateOfId is Guid id
            ? ManualEntryRequest.ForDuplicate(id)
            : new ManualEntryRequest());

    /// <summary>Loads the editor for the given request; a null request opens a blank Journal.</summary>
    public Task OpenAsync(ManualEntryRequest? request) =>
        OpenCoreAsync(request ?? new ManualEntryRequest());

    /// <summary>Loads a blank editor posting as the given type (unsupported types open as Journal).</summary>
    public Task OpenAsync(VoucherType initialType) =>
        OpenCoreAsync(new ManualEntryRequest(initialType));

    private async Task OpenCoreAsync(ManualEntryRequest request)
    {
        _loading = true;
        _touchedRows.Clear();
        _showAllLineErrors = false;
        IsDirty = false;
        Voucher? source = null;
        try
        {
            // Duplicating always opens as a Journal; otherwise unsupported types
            // (Opening) fall back to Journal. Set this first so the selector
            // shows the effective type even with no book open.
            SelectedType = request.DuplicateOfId is not null
                ? VoucherType.Journal
                : IsAvailableEntryType(request.Type) ? request.Type : VoucherType.Journal;

            var session = _shell.Session;
            if (session is null)
            {
                ResetRows();
                _accounts = new Dictionary<Guid, Account>();
                _settings = null;
                PostingAccounts = [];
                AccountChoices = [];
                Narration = Reference = string.Empty;
                Date = DateTimeOffset.Now;
                StatusText = string.Empty;
                ErrorText = "Open a book before posting an entry.";
                Recalculate();
                return;
            }

            _settings = session.Settings;
            var allAccounts = await new AccountRepository(session).GetAllAsync();
            var accountsById = allAccounts.ToDictionary(account => account.Id);
            PostingAccounts = allAccounts
                .Where(account => !account.IsGroup && account.IsActive)
                .ToList();
            _accounts = PostingAccounts.ToDictionary(account => account.Id);

            var closingByAccount = new Dictionary<Guid, long>();
            try
            {
                var trial = await new TrialBalanceService().BuildAsync(
                    session,
                    DateOnly.MinValue,
                    DateOnly.MaxValue);
                foreach (var row in trial.Rows.Where(row => !row.IsGroup))
                {
                    closingByAccount[row.AccountId] = row.ClosingMinor;
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                // Live balances are a hint only; the picker still works without them.
            }

            AccountChoices = PostingAccounts
                .Select(account =>
                {
                    var groupName = account.ParentId is Guid parentId &&
                        accountsById.TryGetValue(parentId, out var parent)
                        ? parent.Name
                        : string.Empty;
                    var balanceText = closingByAccount.TryGetValue(account.Id, out var closing)
                        ? ReportFormatting.Balance(closing, session.Settings)
                        : "\u2014";
                    return new AccountChoice(
                        account,
                        $"{account.Code} {account.Name}",
                        groupName,
                        balanceText);
                })
                .ToList();

            if (request.DuplicateOfId is Guid id)
            {
                source = await new VoucherRepository(session).GetAsync(id);
                if (source is null)
                {
                    ResetDraftFields();
                    ResetRows();
                    Recalculate();
                    ErrorText = "The voucher to duplicate was not found in this book.";
                    return;
                }
            }

            ResetDraftFields();
            ResetRows();

            if (source is null)
            {
                // Sticky date: the next manual entry starts on the last posted date.
                var initialDate = LastEntryDates.TryGetValue(session.Path, out var lastPosted)
                    ? lastPosted
                    : DateOnly.FromDateTime(DateTime.Now);
                Date = new DateTimeOffset(
                    initialDate.Year,
                    initialDate.Month,
                    initialDate.Day,
                    0,
                    0,
                    0,
                    DateTimeOffset.Now.Offset);
                for (var i = 0; i < 3; i++)
                {
                    AddRow();
                }

                StatusText = "Enter a balanced entry; Post is enabled once it balances.";
            }
            else
            {
                Date = DateTimeOffset.Now;
                Narration = source.Narration ?? string.Empty;
                Reference = source.Reference ?? string.Empty;
                foreach (var line in source.Lines)
                {
                    _accounts.TryGetValue(line.AccountId, out var account);
                    var row = new JournalLineRow { Choices = AccountChoices };
                    row.SetAccount(account);
                    row.SideIndex = line.AmountMinor < 0 ? 0 : 1;
                    row.AmountInput = FormatMinor(Math.Abs(line.AmountMinor));
                    row.Memo = line.Memo ?? string.Empty;
                    AttachRow(row);
                    Lines.Add(row);
                }

                StatusText = $"Duplicating voucher {source.Number} — review the draft before posting.";
            }

            Recalculate();
            IsDirty = source is not null;
        }
        finally
        {
            _loading = false;
        }
    }

    private void MarkDirtyIfReady()
    {
        if (!_loading)
        {
            IsDirty = true;
        }
    }

    /// <summary>Shows validation for every line after an attempted post or review.</summary>
    public void RevealValidationErrors()
    {
        _showAllLineErrors = true;
        Recalculate();
    }

    [RelayCommand]
    private void AddLine()
    {
        AddRow();
        MarkDirtyIfReady();
        Recalculate();
    }

    [RelayCommand]
    private void RemoveLine(JournalLineRow? row)
    {
        if (row is null)
        {
            return;
        }

        _touchedRows.Remove(row);
        DetachRow(row);
        Lines.Remove(row);
        MarkDirtyIfReady();
        Recalculate();
    }

    [RelayCommand(CanExecute = nameof(CanPost))]
    private async Task PostAsync()
    {
        var session = _shell.Session;
        if (session is null || _settings is null)
        {
            return;
        }

        Recalculate();
        if (!CanPost)
        {
            return;
        }

        var drafts = BuildDrafts(out _, out var invalidLineCount);
        if (drafts is null || invalidLineCount > 0)
        {
            return;
        }

        var draft = new VoucherDraft(
            SelectedType,
            ToDate(Date),
            string.IsNullOrWhiteSpace(Narration) ? null : Narration.Trim(),
            string.IsNullOrWhiteSpace(Reference) ? null : Reference.Trim(),
            drafts);

        ErrorText = string.Empty;
        var result = await new PostingService(session).PostManualAsync(draft);
        if (!result.Success)
        {
            ErrorText = string.Join(" ", result.Errors);
            return;
        }

        IsDirty = false;
        if (_shell.Session is { } postedSession)
        {
            LastEntryDates[postedSession.Path] = ToDate(Date);
        }

        StatusText = $"Voucher {result.Voucher!.Number} posted.";
        Posted?.Invoke(result.Voucher);
    }

    private List<VoucherLineDraft>? BuildDrafts(out List<string> lineErrors, out int invalidLineCount)
    {
        lineErrors = [];
        invalidLineCount = 0;
        if (_settings is null)
        {
            return null;
        }

        var drafts = new List<VoucherLineDraft>();
        for (var i = 0; i < Lines.Count; i++)
        {
            var row = Lines[i];
            var reportError = _showAllLineErrors || _touchedRows.Contains(row);

            // An untouched starter row with no account, amount, or memo is just
            // spare capacity; it neither blocks posting nor shows an error.
            if (row.AccountId is null &&
                string.IsNullOrWhiteSpace(row.AmountInput) &&
                string.IsNullOrWhiteSpace(row.Memo) &&
                !_touchedRows.Contains(row))
            {
                continue;
            }

            if (row.AccountId is null)
            {
                invalidLineCount++;
                if (reportError)
                {
                    lineErrors.Add($"Line {i + 1}: pick an account.");
                }

                continue;
            }

            if (!AmountExpression.TryEvaluateMinor(
                    row.AmountInput,
                    _settings.DecimalPlaces,
                    CultureInfo.CurrentCulture,
                    out var minor) || minor <= 0)
            {
                invalidLineCount++;
                if (reportError)
                {
                    lineErrors.Add($"Line {i + 1}: enter a positive amount.");
                }

                continue;
            }

            drafts.Add(VoucherDraftFactory.Line(
                row.AccountId.Value,
                row.Side,
                minor,
                string.IsNullOrWhiteSpace(row.Memo) ? null : row.Memo.Trim()));
        }

        return drafts;
    }

    private void Recalculate()
    {
        if (_settings is null)
        {
            return;
        }

        var drafts = BuildDrafts(out var lineErrors, out var invalidLineCount) ?? [];

        var date = ToDate(Date);
        var dateError = date < _settings.BooksStartDate
            ? $"A manual voucher cannot be dated before the books start date {_settings.BooksStartDate:yyyy-MM-dd}."
            : null;

        var countError = Lines.Count < 2
            ? "A voucher must have at least two lines."
            : null;

        var totals = VoucherDraftFactory.Totals(drafts);
        DrTotalText = FormatMinor(totals.DebitMinor);
        CrTotalText = FormatMinor(totals.CreditMinor);
        DifferenceText = drafts.Count == 0
            ? "No amounts entered"
            : totals.DifferenceMinor == 0
                ? $"{FormatMinor(0)} — balanced"
                : $"{FormatMinor(Math.Abs(totals.DifferenceMinor))} excess {(totals.DifferenceMinor > 0 ? "Dr" : "Cr")}";

        RebuildPreview(drafts);

        var errors = new List<string>(lineErrors);
        if (dateError is not null)
        {
            errors.Add(dateError);
        }

        if (countError is not null)
        {
            errors.Add(countError);
        }

        ErrorText = string.Join("  ", errors.Take(4));
        CanPost = errors.Count == 0 && invalidLineCount == 0 &&
            totals.DifferenceMinor == 0 && drafts.Count >= 2;
        PostCommand.NotifyCanExecuteChanged();
    }

    private void RebuildPreview(List<VoucherLineDraft> drafts)
    {
        Preview.Clear();
        foreach (var draft in drafts)
        {
            var label = _accounts.TryGetValue(draft.AccountId, out var account)
                ? $"{account.Code} {account.Name}"
                : "(unknown account)";
            Preview.Add(new JournalPreviewRow(
                label,
                draft.AmountMinor < 0 ? "Dr" : "Cr",
                FormatMinor(Math.Abs(draft.AmountMinor)),
                draft.Memo ?? string.Empty));
        }
    }

    private void AddRow()
    {
        var row = new JournalLineRow
        {
            Choices = AccountChoices,
            SideIndex = Lines.Count % 2 == 0 ? 0 : 1,
        };
        AttachRow(row);
        Lines.Add(row);
    }

    /// <summary>Normalises a typed amount or expression (for example 1200+18%) to money.</summary>
    public void CommitRowAmount(JournalLineRow row)
    {
        if (_settings is null)
        {
            return;
        }

        if (AmountExpression.TryEvaluateMinor(
                row.AmountInput,
                _settings.DecimalPlaces,
                CultureInfo.CurrentCulture,
                out var minor) && minor > 0)
        {
            var formatted = FormatMinor(minor);
            if (!string.Equals(row.AmountInput, formatted, StringComparison.Ordinal))
            {
                row.AmountInput = formatted;
            }
        }
    }

    /// <summary>Fills an empty current-row amount with the outstanding difference on the balancing side.</summary>
    public bool AutoFillRowAmount(JournalLineRow row)
    {
        if (!string.IsNullOrWhiteSpace(row.AmountInput))
        {
            return false;
        }

        return AutoBalance(row);
    }

    /// <summary>Sets this row's side and amount so the voucher balances against the other rows.</summary>
    public bool AutoBalance(JournalLineRow row)
    {
        if (_settings is null)
        {
            return false;
        }

        var (debit, credit) = SumOtherRows(row);
        var difference = debit - credit;
        if (difference == 0)
        {
            return false;
        }

        row.SideIndex = difference > 0 ? 1 : 0;
        row.AmountInput = FormatMinor(Math.Abs(difference));
        return true;
    }

    private (long DebitMinor, long CreditMinor) SumOtherRows(JournalLineRow exclude)
    {
        long debit = 0;
        long credit = 0;
        if (_settings is null)
        {
            return (0, 0);
        }

        foreach (var line in Lines)
        {
            if (ReferenceEquals(line, exclude))
            {
                continue;
            }

            if (!AmountExpression.TryEvaluateMinor(
                    line.AmountInput,
                    _settings.DecimalPlaces,
                    CultureInfo.CurrentCulture,
                    out var minor) || minor <= 0)
            {
                continue;
            }

            if (line.SideIndex == 0)
            {
                debit += minor;
            }
            else
            {
                credit += minor;
            }
        }

        return (debit, credit);
    }

    private void AttachRow(JournalLineRow row)
    {
        row.PropertyChanged += OnRowChanged;
    }

    private void DetachRow(JournalLineRow row)
    {
        row.PropertyChanged -= OnRowChanged;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is JournalLineRow row)
        {
            _touchedRows.Add(row);
        }

        MarkDirtyIfReady();
        Recalculate();
    }

    private void ResetDraftFields()
    {
        Narration = string.Empty;
        Reference = string.Empty;
        Date = DateTimeOffset.Now;
        ErrorText = string.Empty;
        StatusText = string.Empty;
    }

    private void ResetRows()
    {
        foreach (var row in Lines)
        {
            DetachRow(row);
        }

        Lines.Clear();
        Preview.Clear();
        DrTotalText = CrTotalText = DifferenceText = string.Empty;
        CanPost = false;
        PostCommand.NotifyCanExecuteChanged();
    }

    private string FormatMinor(long minor) => _settings is null
        ? minor.ToString(CultureInfo.CurrentCulture)
        : new Money(minor, _settings.DecimalPlaces, _settings.Currency).Format(CultureInfo.CurrentCulture);

    private static bool IsAvailableEntryType(VoucherType type) =>
        Array.IndexOf(EntryTypes, type) >= 0;

    private static DateOnly ToDate(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.Date);
}
