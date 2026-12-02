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
/// The manual journal entry editor. Lines are converted into signed drafts
/// (debit negative, credit positive) through <see cref="VoucherDraftFactory"/>;
/// the type is always <see cref="VoucherType.Journal"/> — opening vouchers go
/// through the opening balance flow, and <see cref="PostingService"/> refuses
/// anything else.
/// </summary>
public partial class ManualJournalViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyDictionary<Guid, Account> _accounts = new Dictionary<Guid, Account>();
    private BookSettings? _settings;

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

    [ObservableProperty]
    public partial DateTimeOffset Date { get; set; } = DateTimeOffset.Now;

    partial void OnDateChanged(DateTimeOffset value) => Recalculate();

    [ObservableProperty]
    public partial string Narration { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Reference { get; set; } = string.Empty;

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

    /// <summary>Loads a blank editor, or pre-fills it from the voucher being duplicated.</summary>
    public async Task OpenAsync(Guid? duplicateOfId = null)
    {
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
            ErrorText = "Open a book before posting a manual journal.";
            Recalculate();
            return;
        }

        _settings = session.Settings;
        PostingAccounts = (await new AccountRepository(session).GetAllAsync())
            .Where(account => !account.IsGroup && account.IsActive)
            .ToList();
        _accounts = PostingAccounts.ToDictionary(account => account.Id);

        Voucher? source = null;
        if (duplicateOfId is Guid id)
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

            StatusText = "Enter a balanced journal; Post is enabled once it balances.";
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
    }

    [RelayCommand]
    private void AddLine()
    {
        AddRow();
        Recalculate();
    }

    [RelayCommand]
    private void RemoveLine(JournalLineRow? row)
    {
        if (row is null)
        {
            return;
        }

        DetachRow(row);
        Lines.Remove(row);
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

        var drafts = BuildDrafts(out _);
        if (drafts is null)
        {
            return;
        }

        var draft = new VoucherDraft(
            VoucherType.Journal,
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

        StatusText = $"Voucher {result.Voucher!.Number} posted.";
        Posted?.Invoke(result.Voucher);
    }

    private List<VoucherLineDraft>? BuildDrafts(out List<string> lineErrors)
    {
        lineErrors = [];
        if (_settings is null)
        {
            return null;
        }

        var drafts = new List<VoucherLineDraft>();
        for (var i = 0; i < Lines.Count; i++)
        {
            var row = Lines[i];
            if (row.AccountId is null)
            {
                lineErrors.Add($"Line {i + 1}: pick an account.");
                continue;
            }

            if (!OpeningBalanceAmount.TryParseMinor(
                    row.AmountInput,
                    _settings.DecimalPlaces,
                    CultureInfo.CurrentCulture,
                    out var minor) || minor == 0)
            {
                lineErrors.Add($"Line {i + 1}: enter a positive amount.");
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

        var drafts = BuildDrafts(out var lineErrors) ?? [];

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
        CanPost = errors.Count == 0 && totals.DifferenceMinor == 0 && drafts.Count >= 2;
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

    private void OnRowChanged(object? sender, PropertyChangedEventArgs args) =>
        Recalculate();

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

    private static DateOnly ToDate(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.Date);
}
