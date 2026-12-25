using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>
/// One manual journal entry line. The account is set through the account
/// picker; the side and amount stay in the natural Dr/Cr presentation the
/// user sees, and <see cref="VoucherDraftFactory"/> produces the signed line.
/// </summary>
public sealed partial class JournalLineRow : ObservableObject
{
    private Account? _account;

    public Guid? AccountId => _account?.Id;

    public string AccountLabel => _account is null ? "Search account..." : $"{_account.Code} {_account.Name}";

    public override string ToString() => $"{AccountLabel} · {Side} · {AmountInput}";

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
/// Payment or Contra). Opening vouchers go through the opening balance flow,
/// and <see cref="PostingService"/> refuses them here; Sales and Purchase stay
/// Flow templates and are not offered. Duplicating a voucher always opens as
/// a Journal.
/// </summary>
public partial class ManualJournalViewModel : ObservableObject
{
    private static readonly VoucherType[] EntryTypes =
    [
        VoucherType.Journal,
        VoucherType.Receipt,
        VoucherType.Payment,
        VoucherType.Contra,
    ];

    private readonly ShellViewModel _shell;
    private readonly HashSet<JournalLineRow> _touchedRows = [];
    private IReadOnlyDictionary<Guid, Account> _accounts = new Dictionary<Guid, Account>();
    private BookSettings? _settings;
    private bool _loading;
    private bool _showAllLineErrors;
    private bool _isDirty;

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
            // (Opening, Sales, Purchase) fall back to Journal. Set this first so
            // the selector shows the effective type even with no book open.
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
                Narration = Reference = string.Empty;
                Date = DateTimeOffset.Now;
                StatusText = string.Empty;
                ErrorText = "Open a book before posting an entry.";
                Recalculate();
                return;
            }

            _settings = session.Settings;
            PostingAccounts = (await new AccountRepository(session).GetAllAsync())
                .Where(account => !account.IsGroup && account.IsActive)
                .ToList();
            _accounts = PostingAccounts.ToDictionary(account => account.Id);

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
            Date = DateTimeOffset.Now;

            if (source is null)
            {
                for (var i = 0; i < 3; i++)
                {
                    AddRow();
                }

                StatusText = "Enter a balanced entry; Post is enabled once it balances.";
            }
            else
            {
                Narration = source.Narration ?? string.Empty;
                Reference = source.Reference ?? string.Empty;
                foreach (var line in source.Lines)
                {
                    _accounts.TryGetValue(line.AccountId, out var account);
                    var row = new JournalLineRow();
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
            if (row.AccountId is null)
            {
                invalidLineCount++;
                if (reportError)
                {
                    lineErrors.Add($"Line {i + 1}: pick an account.");
                }

                continue;
            }

            if (!OpeningBalanceAmount.TryParseMinor(
                    row.AmountInput,
                    _settings.DecimalPlaces,
                    CultureInfo.CurrentCulture,
                    out var minor) || minor == 0)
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
        var row = new JournalLineRow();
        AttachRow(row);
        Lines.Add(row);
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
