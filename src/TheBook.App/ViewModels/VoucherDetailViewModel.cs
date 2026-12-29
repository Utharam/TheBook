using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Core.Bills;
using TheBook.Core.CostCentres;
using TheBook.Data;
using TheBook.Data.Audit;

namespace TheBook_App.ViewModels;

/// <summary>Navigation request for the voucher workspace, optionally carrying the list context.</summary>
public sealed record VoucherNavigationRequest(
    Guid VoucherId,
    IReadOnlyList<Guid>? VoucherIds = null,
    string? ContextLabel = null);

/// <summary>One voucher line shown with natural Dr/Cr amounts and view selection state.</summary>
public sealed partial class VoucherLineRow : ObservableObject
{
    public VoucherLineRow(
        Guid lineId,
        Guid accountId,
        string accountCode,
        string accountName,
        string debitText,
        string creditText,
        string memo,
        string fxAnnotationText = "",
        string costCentreAnnotationText = "",
        string billAnnotationText = "")
    {
        LineId = lineId;
        AccountId = accountId;
        AccountCode = accountCode;
        AccountName = accountName;
        DebitText = debitText;
        CreditText = creditText;
        Memo = memo;
        FxAnnotationText = fxAnnotationText;
        CostCentreAnnotationText = costCentreAnnotationText;
        BillAnnotationText = billAnnotationText;
    }

    public Guid LineId { get; }

    public Guid AccountId { get; }

    public string AccountCode { get; }

    public string AccountName { get; }

    public string AccountLabel =>
        string.IsNullOrEmpty(AccountCode) ? AccountName : $"{AccountCode} {AccountName}";

    public string DebitText { get; }

    public string CreditText { get; }

    public string Memo { get; }

    /// <summary>
    /// Foreign-currency annotation for this line (for example
    /// "USD 100.00 @ 83.5025"), empty for base-currency lines. The base
    /// debit/credit amounts above stay exactly as posted.
    /// </summary>
    public string FxAnnotationText { get; }

    public bool HasFx => !string.IsNullOrEmpty(FxAnnotationText);

    /// <summary>
    /// Read-only cost-centre annotation for this line (for example
    /// "CC: Sales — 5,000.00"), shown even when the Cost Centres feature is
    /// later turned off, because posted allocations are history.
    /// </summary>
    public string CostCentreAnnotationText { get; }

    public bool HasCostCentres => !string.IsNullOrEmpty(CostCentreAnnotationText);

    /// <summary>
    /// Read-only bill allocation annotation for this line (for example
    /// "Bill INV-001 (New Ref) — 1,000.00"), shown even when the Bill-wise
    /// feature is later turned off, because posted allocations are history.
    /// </summary>
    public string BillAnnotationText { get; }

    public bool HasBills => !string.IsNullOrEmpty(BillAnnotationText);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>Another voucher from the same flow run.</summary>
public sealed record VoucherSummaryRow(Guid VoucherId, string Number, string DateText, string Type);

/// <summary>One audit note recorded on this voucher, shown read-only.</summary>
public sealed record VoucherAuditNoteRow(
    AuditNote Note,
    string Number,
    string DateText,
    string ReasonLabel,
    string Narrative,
    string CreatedText)
{
    public override string ToString() => $"{Number} [{ReasonLabel}] {Narrative}";
}

/// <summary>A reversal request captured by the page's dialog.</summary>
public sealed record ReversalRequest(DateOnly Date, string Narration);

/// <summary>
/// The voucher detail page state: metadata, lines, totals, navigation through
/// the source list, the reversal relationship and flow-run siblings.
/// </summary>
public partial class VoucherDetailViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyList<Guid> _navigationIds = [];
    private int _navigationIndex = -1;
    private int _selectedLineIndex = -1;
    private string _navigationContextLabel = "All vouchers";

    /// <summary>The page shows the reverse dialog and returns the request, or null on cancel.</summary>
    public event Func<Task<ReversalRequest?>>? ReverseRequested;

    /// <summary>Raised so the page navigates to the duplicate pre-filled journal.</summary>
    public event Action<Guid>? DuplicateRequested;

    /// <summary>Raised by the page to record an audit note on this voucher; returns the saved note.</summary>
    public event Func<Task<AuditNote?>>? AddNoteRequested;

    public VoucherDetailViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    public Voucher? Voucher { get; private set; }

    public ObservableCollection<VoucherLineRow> Lines { get; } = [];

    public ObservableCollection<VoucherSummaryRow> SiblingVouchers { get; } = [];

    /// <summary>Audit notes recorded on this voucher (append-only, read-only here).</summary>
    public ObservableCollection<VoucherAuditNoteRow> AuditNotes { get; } = [];

    public bool HasAuditNotes => AuditNotes.Count > 0;

    public bool ShowNoAuditNotes => !HasAuditNotes;

    /// <summary>Reloads this voucher's audit notes after one was added.</summary>
    public async Task ReloadAuditNotesAsync()
    {
        if (Voucher is null || _shell.Session is null)
        {
            return;
        }

        await LoadAuditNotesAsync(Voucher.Id, _shell.Session);
    }

    private async Task LoadAuditNotesAsync(Guid voucherId, BookSession session)
    {
        AuditNotes.Clear();
        foreach (var note in await new AuditNoteRepository(session).GetByVoucherAsync(voucherId))
        {
            AuditNotes.Add(new VoucherAuditNoteRow(
                note,
                note.Number,
                note.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                AuditReasonCodes.DisplayLabel(note.Reason),
                note.Narrative,
                note.CreatedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm", CultureInfo.CurrentCulture)));
        }

        OnPropertyChanged(nameof(HasAuditNotes));
        OnPropertyChanged(nameof(ShowNoAuditNotes));
    }

    /// <summary>Adds an audit note on this voucher through the page dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    public async Task AddAuditNoteAsync()
    {
        if (Voucher is null || AddNoteRequested is null)
        {
            return;
        }

        var note = await AddNoteRequested();
        if (note is not null)
        {
            await ReloadAuditNotesAsync();
            StatusText = $"Audit note {note.Number} added. Notes never affect balances.";
        }
    }

    [ObservableProperty]
    public partial bool NotFound { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    partial void OnErrorTextChanged(string value) =>
        OnPropertyChanged(nameof(HasErrorText));

    partial void OnStatusTextChanged(string value) =>
        OnPropertyChanged(nameof(HasStatusText));

    public bool HasErrorText => !string.IsNullOrEmpty(ErrorText);

    public bool HasStatusText => !string.IsNullOrEmpty(StatusText);

    /// <summary>Reversal created from this voucher, when it has one.</summary>
    public Voucher? ReversalVoucher { get; private set; }

    /// <summary>The voucher this one reverses, when it is itself a reversal.</summary>
    public Voucher? OriginalVoucher { get; private set; }

    public string Number => Voucher?.Number ?? string.Empty;

    public string TypeText => Voucher?.Type.ToString() ?? string.Empty;

    public string HeaderKickerText =>
        Voucher is null ? string.Empty : $"{Voucher.Type.ToString().ToUpperInvariant()} VOUCHER";

    public string DateText => Voucher?.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? string.Empty;

    public string DateDisplayText =>
        Voucher?.Date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture) ?? string.Empty;

    public string LifecycleText
    {
        get
        {
            if (Voucher is null)
            {
                return string.Empty;
            }

            if (Voucher.IsReversal)
            {
                return "REVERSAL";
            }

            return Voucher.IsReversed ? "REVERSED" : "POSTED";
        }
    }

    public string NarrationText => Voucher?.Narration ?? string.Empty;

    public string NarrationDisplayText =>
        string.IsNullOrWhiteSpace(Voucher?.Narration) ? "No narration." : Voucher.Narration;

    public string ReferenceText => Voucher?.Reference ?? string.Empty;

    public string ReferenceDisplayText =>
        string.IsNullOrWhiteSpace(Voucher?.Reference) ? "No reference" : Voucher.Reference;

    public string TotalDebitText { get; private set; } = string.Empty;

    public string TotalCreditText { get; private set; } = string.Empty;

    public bool IsBalanced { get; private set; }

    public string BalanceText => string.IsNullOrEmpty(TotalDebitText)
        ? string.Empty
        : IsBalanced
            ? "Balanced"
            : "Out of balance";

    /// <summary>True for a voucher that may be reversed once; a reversal itself can never be reversed.</summary>
    public bool CanReverse => Voucher is { IsReversal: false, IsReversed: false };

    public string ReversalStatusText
    {
        get
        {
            if (Voucher is null)
            {
                return string.Empty;
            }

            if (Voucher.IsReversal)
            {
                return OriginalVoucher is null
                    ? "Reversal voucher"
                    : $"Reversal of {OriginalVoucher.Number}";
            }

            return Voucher.IsReversed
                ? "Reversed"
                : "Not reversed";
        }
    }

    public bool ShowReversalLink => ReversalVoucher is not null;

    public string ReversalLinkText => ReversalVoucher is null
        ? string.Empty
        : $"Reversed by {ReversalVoucher.Number}";

    public bool ShowOriginalLink => Voucher?.IsReversal == true && OriginalVoucher is not null;

    public string OriginalLinkText => OriginalVoucher is null
        ? string.Empty
        : OriginalVoucher.Number;

    public Guid? ReversalVoucherId => ReversalVoucher?.Id;

    public Guid? OriginalVoucherId => Voucher?.ReversalOfId;

    public bool ShowSiblings => SiblingVouchers.Count > 0;

    public bool CanDuplicate => Voucher is not null;

    public bool CanGoPrevious => _navigationIndex > 0;

    public bool CanGoNext => _navigationIndex >= 0 && _navigationIndex < _navigationIds.Count - 1;

    public string NavigationPositionText => _navigationIndex >= 0 && _navigationIds.Count > 0
        ? $"{_navigationIndex + 1} / {_navigationIds.Count}"
        : string.Empty;

    public string NavigationContextText => _navigationIds.Count > 0 ? _navigationContextLabel : string.Empty;

    public VoucherLineRow? SelectedLine =>
        _selectedLineIndex >= 0 && _selectedLineIndex < Lines.Count ? Lines[_selectedLineIndex] : null;

    /// <summary>The selected ledger line's index, or -1 when there are no lines.</summary>
    public int SelectedLineIndex => _selectedLineIndex;

    /// <summary>Selects a ledger line by index; out-of-range indexes are ignored.</summary>
    public bool SelectLineAt(int index)
    {
        if (index < 0 || index >= Lines.Count)
        {
            return false;
        }

        SetSelectedLine(index);
        return true;
    }

    /// <summary>Loads one voucher with an all-book navigation context.</summary>
    public Task LoadAsync(Guid voucherId) =>
        LoadAsync(new VoucherNavigationRequest(voucherId));

    /// <summary>Loads one voucher and the optional source list used for previous/next navigation.</summary>
    public async Task LoadAsync(VoucherNavigationRequest request)
    {
        StatusText = string.Empty;
        var session = _shell.Session;
        if (session is null)
        {
            NotFound = true;
            ErrorText = "Open a book before viewing a voucher.";
            ClearVoucher();
            return;
        }

        var ids = request.VoucherIds;
        var label = request.ContextLabel ?? "All vouchers";
        if (ids is null || ids.Count == 0 || !ids.Contains(request.VoucherId))
        {
            ids = await new VoucherRepository(session).GetOrderedIdsAsync();
            label = "All vouchers";
        }

        _navigationIds = ids;
        _navigationContextLabel = label;
        _navigationIndex = IndexOf(request.VoucherId);
        await LoadVoucherCoreAsync(request.VoucherId, session, clearStatus: false);
    }

    private async Task LoadVoucherCoreAsync(Guid voucherId, BookSession session, bool clearStatus)
    {
        if (clearStatus)
        {
            StatusText = string.Empty;
        }

        var voucher = await new VoucherRepository(session).GetAsync(voucherId);
        if (voucher is null)
        {
            NotFound = true;
            ErrorText = $"No voucher with id {voucherId} exists in this book. " +
                "It may have been entered in another book.";
            ClearVoucher();
            return;
        }

        NotFound = false;
        ErrorText = string.Empty;
        Voucher = voucher;

        var accounts = (await new AccountRepository(session).GetAllAsync())
            .ToDictionary(a => a.Id);

        // Cost-centre names for the read-only annotations (inactive included:
        // historical allocations must still read sensibly).
        var centreLabels = new Dictionary<Guid, string>();
        try
        {
            foreach (var centre in await new CostCentreRepository(session).GetCentresAsync())
            {
                centreLabels[centre.Id] = centre.Code is { Length: > 0 } code
                    ? $"{centre.Name} ({code})"
                    : centre.Name;
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // Annotations fall back to ids below.
        }

        Lines.Clear();
        _selectedLineIndex = -1;
        long debitMinor = 0;
        long creditMinor = 0;
        foreach (var line in voucher.Lines)
        {
            var code = string.Empty;
            var name = "(unknown account)";
            if (accounts.TryGetValue(line.AccountId, out var account))
            {
                code = account.Code;
                name = account.Name;
            }

            if (line.AmountMinor < 0)
            {
                debitMinor = checked(debitMinor - line.AmountMinor);
            }
            else if (line.AmountMinor > 0)
            {
                creditMinor = checked(creditMinor + line.AmountMinor);
            }

            Lines.Add(new VoucherLineRow(
                line.Id,
                line.AccountId,
                code,
                name,
                line.AmountMinor < 0 ? FormatMinor(-line.AmountMinor, session.Settings) : string.Empty,
                line.AmountMinor > 0 ? FormatMinor(line.AmountMinor, session.Settings) : string.Empty,
                line.Memo ?? string.Empty,
                FormatFxAnnotation(line, session.Settings),
                FormatCostCentreAnnotation(line, centreLabels, session.Settings),
                FormatBillAnnotation(line, session.Settings)));
        }

        if (Lines.Count > 0)
        {
            _selectedLineIndex = 0;
            Lines[0].IsSelected = true;
        }

        TotalDebitText = FormatMinor(debitMinor, session.Settings);
        TotalCreditText = FormatMinor(creditMinor, session.Settings);
        IsBalanced = debitMinor == creditMinor;

        var repository = new VoucherRepository(session);
        ReversalVoucher = await repository.GetReversalOfAsync(voucher.Id);
        OriginalVoucher = voucher.IsReversal && voucher.ReversalOfId is Guid originalId
            ? await repository.GetAsync(originalId)
            : null;

        SiblingVouchers.Clear();
        if (voucher.FlowRunId is Guid runId)
        {
            foreach (var sibling in await repository.GetByFlowRunAsync(runId))
            {
                if (sibling.Id == voucher.Id)
                {
                    continue;
                }

                SiblingVouchers.Add(new VoucherSummaryRow(
                    sibling.Id,
                    sibling.Number,
                    sibling.Date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
                    sibling.Type.ToString()));
            }
        }

        await LoadAuditNotesAsync(voucher.Id, session);

        NotifyAll();
        ReverseCommand.NotifyCanExecuteChanged();
        DuplicateAsJournalCommand.NotifyCanExecuteChanged();
        AddAuditNoteCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Moves the selected ledger row by one position.</summary>
    public bool MoveLineSelection(int delta)
    {
        if (Lines.Count == 0)
        {
            return false;
        }

        var current = _selectedLineIndex < 0 ? 0 : _selectedLineIndex;
        var next = Math.Clamp(current + delta, 0, Lines.Count - 1);
        SetSelectedLine(next);
        return true;
    }

    public bool SelectFirstLine()
    {
        if (Lines.Count == 0)
        {
            return false;
        }

        SetSelectedLine(0);
        return true;
    }

    public bool SelectLastLine()
    {
        if (Lines.Count == 0)
        {
            return false;
        }

        SetSelectedLine(Lines.Count - 1);
        return true;
    }

    public bool SelectLine(VoucherLineRow row)
    {
        var index = Lines.IndexOf(row);
        if (index < 0)
        {
            return false;
        }

        SetSelectedLine(index);
        return true;
    }

    /// <summary>Opens a reversal, original or sibling voucher while keeping the current list where possible.</summary>
    public async Task OpenLinkedAsync(Guid voucherId)
    {
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        StatusText = string.Empty;
        if (_navigationIds.Contains(voucherId))
        {
            _navigationIndex = IndexOf(voucherId);
            await LoadVoucherCoreAsync(voucherId, session, clearStatus: false);
            return;
        }

        await LoadAsync(new VoucherNavigationRequest(voucherId));
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private async Task PreviousAsync()
    {
        if (!CanGoPrevious || _shell.Session is not BookSession session)
        {
            return;
        }

        var target = _navigationIds[_navigationIndex - 1];
        _navigationIndex--;
        await LoadVoucherCoreAsync(target, session, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync()
    {
        if (!CanGoNext || _shell.Session is not BookSession session)
        {
            return;
        }

        var target = _navigationIds[_navigationIndex + 1];
        _navigationIndex++;
        await LoadVoucherCoreAsync(target, session, clearStatus: true);
    }

    [RelayCommand(CanExecute = nameof(CanReverse))]
    private async Task ReverseAsync()
    {
        if (Voucher is null)
        {
            return;
        }

        ErrorText = string.Empty;
        ReversalRequest? request = null;
        if (ReverseRequested is not null)
        {
            request = await ReverseRequested();
        }

        if (request is null)
        {
            return;
        }

        var session = _shell.Session!;
        var originalId = Voucher.Id;
        var result = await new PostingService(session).ReverseAsync(
            originalId,
            request.Date,
            string.IsNullOrWhiteSpace(request.Narration) ? null : request.Narration.Trim());
        if (!result.Success)
        {
            ErrorText = string.Join(" ", result.Errors);
            return;
        }

        var message = $"Voucher {Voucher.Number} was reversed by {result.Voucher!.Number}.";
        await LoadVoucherCoreAsync(originalId, session, clearStatus: true);
        StatusText = message;
    }

    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private void DuplicateAsJournal()
    {
        if (Voucher is null)
        {
            return;
        }

        ErrorText = string.Empty;
        DuplicateRequested?.Invoke(Voucher.Id);
    }

    private void SetSelectedLine(int index)
    {
        if (index < 0 || index >= Lines.Count)
        {
            return;
        }

        if (_selectedLineIndex >= 0 && _selectedLineIndex < Lines.Count)
        {
            Lines[_selectedLineIndex].IsSelected = false;
        }

        _selectedLineIndex = index;
        Lines[index].IsSelected = true;
        OnPropertyChanged(nameof(SelectedLine));
        OnPropertyChanged(nameof(SelectedLineIndex));
    }

    private void ClearVoucher()
    {
        Voucher = null;
        ReversalVoucher = null;
        OriginalVoucher = null;
        Lines.Clear();
        SiblingVouchers.Clear();
        AuditNotes.Clear();
        OnPropertyChanged(nameof(HasAuditNotes));
        OnPropertyChanged(nameof(ShowNoAuditNotes));
        _selectedLineIndex = -1;
        TotalDebitText = string.Empty;
        TotalCreditText = string.Empty;
        IsBalanced = false;
        _navigationIds = [];
        _navigationIndex = -1;
        _navigationContextLabel = "All vouchers";
        NotifyAll();
        ReverseCommand.NotifyCanExecuteChanged();
        DuplicateAsJournalCommand.NotifyCanExecuteChanged();
        AddAuditNoteCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(Voucher));
        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(HeaderKickerText));
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(DateDisplayText));
        OnPropertyChanged(nameof(LifecycleText));
        OnPropertyChanged(nameof(NarrationText));
        OnPropertyChanged(nameof(NarrationDisplayText));
        OnPropertyChanged(nameof(ReferenceText));
        OnPropertyChanged(nameof(ReferenceDisplayText));
        OnPropertyChanged(nameof(TotalDebitText));
        OnPropertyChanged(nameof(TotalCreditText));
        OnPropertyChanged(nameof(IsBalanced));
        OnPropertyChanged(nameof(BalanceText));
        OnPropertyChanged(nameof(CanReverse));
        OnPropertyChanged(nameof(ReversalStatusText));
        OnPropertyChanged(nameof(ShowReversalLink));
        OnPropertyChanged(nameof(ReversalLinkText));
        OnPropertyChanged(nameof(ShowOriginalLink));
        OnPropertyChanged(nameof(OriginalLinkText));
        OnPropertyChanged(nameof(ReversalVoucherId));
        OnPropertyChanged(nameof(OriginalVoucherId));
        OnPropertyChanged(nameof(ShowSiblings));
        OnPropertyChanged(nameof(HasAuditNotes));
        OnPropertyChanged(nameof(ShowNoAuditNotes));
        OnPropertyChanged(nameof(CanDuplicate));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(NavigationPositionText));
        OnPropertyChanged(nameof(NavigationContextText));
        OnPropertyChanged(nameof(SelectedLine));
        OnPropertyChanged(nameof(SelectedLineIndex));
    }

    private int IndexOf(Guid voucherId)
    {
        for (var i = 0; i < _navigationIds.Count; i++)
        {
            if (_navigationIds[i] == voucherId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Formats one line's cost-centre splits as positive magnitudes under the
    /// line (the line's own Dr/Cr column carries the side), or empty when the
    /// line is unallocated.
    /// </summary>
    private static string FormatCostCentreAnnotation(
        VoucherLine line,
        IReadOnlyDictionary<Guid, string> centreLabels,
        BookSettings settings) =>
        line.CostAllocations is { Count: > 0 } allocations
            ? "CC: " + string.Join(" · ", allocations.Select(allocation =>
                $"{centreLabels.GetValueOrDefault(allocation.CostCentreId, $"Cost centre {allocation.CostCentreId:N}")} — {FormatMinor(Math.Abs(allocation.AmountMinor), settings)}"))
            : string.Empty;

    /// <summary>
    /// Formats one line's bill allocations as positive magnitudes under the
    /// line (the line's own Dr/Cr column carries the side), including bill
    /// and due dates when known, or empty when unallocated.
    /// </summary>
    private static string FormatBillAnnotation(VoucherLine line, BookSettings settings) =>
        line.BillAllocations is { Count: > 0 } allocations
            ? string.Join(" · ", allocations.Select(allocation => FormatBillAllocation(allocation, settings)))
            : string.Empty;

    private static string FormatBillAllocation(VoucherLineBillAllocation allocation, BookSettings settings)
    {
        var amount = FormatMinor(Math.Abs(allocation.AmountMinor), settings);
        var dates = string.Empty;
        if (allocation.BillDate is DateOnly billDate)
        {
            dates = $" ({billDate:yyyy-MM-dd}";
            dates += allocation.DueDate is DateOnly dueDate
                ? $", due {dueDate:yyyy-MM-dd})"
                : ")";
        }

        return allocation.Type switch
        {
            BillAllocationType.NewRef =>
                $"Bill {allocation.BillNumber ?? "—"} (New Ref){dates} — {amount}",
            BillAllocationType.AgainstRef =>
                $"Bill {allocation.BillNumber ?? "—"} (Against Ref){dates} — {amount}",
            _ => $"On Account — {amount}",
        };
    }

    private static string FormatMinor(long minor, BookSettings settings) =>
        new Money(minor, settings.DecimalPlaces, settings.Currency).Format(CultureInfo.CurrentCulture);

    /// <summary>
    /// Formats one line's foreign-currency detail, or empty when the line is
    /// in the book currency. Base-currency lines keep their amounts untouched;
    /// only the original foreign amount and rate are annotated here.
    /// </summary>
    private static string FormatFxAnnotation(VoucherLine line, BookSettings settings)
    {
        if (string.IsNullOrWhiteSpace(line.CurrencyCode) ||
            string.Equals(line.CurrencyCode, settings.Currency, StringComparison.OrdinalIgnoreCase) ||
            line.FxAmountMinor is not long fxMinor ||
            line.FxScale is not int scale ||
            string.IsNullOrWhiteSpace(line.FxRate) ||
            scale is < FxConversion.MinScale or > FxConversion.MaxScale)
        {
            return string.Empty;
        }

        var rateText = FxConversion.TryParseRate(line.FxRate, out var rate)
            ? FxConversion.FormatRate(rate)
            : line.FxRate;
        var fxAmount = new Money(Math.Abs(fxMinor), scale, line.CurrencyCode).Format(CultureInfo.CurrentCulture);
        return $"{line.CurrencyCode} {fxAmount} @ {rateText}";
    }
}
