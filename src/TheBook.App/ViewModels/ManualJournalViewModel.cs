using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Core.CostCentres;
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

    public string AccountLabel => _account?.Name ?? string.Empty;

    /// <summary>The posting-account choices shared by every row of this draft.</summary>
    public IReadOnlyList<AccountChoice> Choices { get; init; } = [];

    public override string ToString() =>
        string.IsNullOrEmpty(AccountLabel)
            ? $"{(SideIndex == 0 ? "Debit" : "Credit")} · {AmountInput}"
            : $"{AccountLabel} · {(SideIndex == 0 ? "Debit" : "Credit")} · {AmountInput}";

    /// <summary>
    /// Sets the picked account and refreshes the row's label. Picking a
    /// different account drops any bill allocations sized/referenced for the
    /// old account, so a settlement can never land on the wrong ledger.
    /// </summary>
    public void SetAccount(Account? account)
    {
        var previousId = _account?.Id;
        _account = account;
        if (previousId != account?.Id)
        {
            ClearBillAllocations();
        }

        OnPropertyChanged(nameof(AccountId));
        OnPropertyChanged(nameof(AccountLabel));
        OnPropertyChanged(nameof(IsBillWiseAccount));
    }

    /// <summary>True when the picked account maintains bill-by-bill details.</summary>
    public bool IsBillWiseAccount => _account is { IsBillWise: true };

    /// <summary>0 = debit, 1 = credit, mirrored by the row's ComboBox.</summary>
    [ObservableProperty]
    public partial int SideIndex { get; set; }

    public DebitCredit Side => SideIndex == 0 ? DebitCredit.Debit : DebitCredit.Credit;

    [ObservableProperty]
    public partial string AmountInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Memo { get; set; } = string.Empty;

    // ---- Foreign-currency (Forex) details for this line ----
    // The foreign amount is entered as a positive magnitude; its sign is
    // derived from Side when the draft is built, so flipping Dr/Cr keeps the
    // FX amount on the same side as the base amount (a validator invariant).

    /// <summary>Three-letter foreign currency code (empty for a base-currency line).</summary>
    [ObservableProperty]
    public partial string FxCurrency { get; set; } = string.Empty;

    /// <summary>Foreign amount as entered, at <see cref="FxScaleInput"/> decimal places.</summary>
    [ObservableProperty]
    public partial string FxAmountInput { get; set; } = string.Empty;

    /// <summary>Invariant rate text: base units per 1 foreign unit (for example 83.5025).</summary>
    [ObservableProperty]
    public partial string FxRateInput { get; set; } = string.Empty;

    /// <summary>Foreign-currency decimal places (0–4) the foreign amount was entered at.</summary>
    [ObservableProperty]
    public partial string FxScaleInput { get; set; } = "2";

    /// <summary>True on every row while the book's Forex feature is on; drives the FX button.</summary>
    [ObservableProperty]
    public partial bool ShowFxButton { get; set; }

    /// <summary>True once any FX field carries text, including a half-filled editor.</summary>
    public bool HasFx =>
        !string.IsNullOrWhiteSpace(FxCurrency) ||
        !string.IsNullOrWhiteSpace(FxAmountInput) ||
        !string.IsNullOrWhiteSpace(FxRateInput);

    /// <summary>Compact annotation shown under a line that carries FX details.</summary>
    public string FxAnnotationText => HasFx
        ? $"{FxCurrency.Trim().ToUpperInvariant()} {FxAmountInput.Trim()} @ {FxRateInput.Trim()}".Trim()
        : string.Empty;

    /// <summary>Removes every FX field, returning the line to plain base currency.</summary>
    public void ClearFxFields()
    {
        FxCurrency = string.Empty;
        FxAmountInput = string.Empty;
        FxRateInput = string.Empty;
        FxScaleInput = "2";
    }

    // ---- Cost-centre allocation for this line (F11 Cost Centres) ----
    // Magnitudes are stored positive; the sign is applied from Side when the
    // draft is built, so flipping Dr/Cr keeps the split on the line's side.

    /// <summary>One saved split on this line: an active leaf centre and a positive magnitude.</summary>
    public sealed record RowAllocation(Guid CostCentreId, string CentreLabel, long AmountMinor, string AmountText);

    private readonly List<RowAllocation> _costAllocations = [];

    /// <summary>The saved cost-centre splits on this line (empty = unallocated).</summary>
    public IReadOnlyList<RowAllocation> CostAllocations => _costAllocations;

    /// <summary>True while the book's Cost Centres feature is on; drives the CC button.</summary>
    [ObservableProperty]
    public partial bool ShowCcButton { get; set; }

    public bool HasCostAllocations => _costAllocations.Count > 0;

    /// <summary>Compact chip text: "No allocation", "1 centre · x", or "n splits · total".</summary>
    public string CostCentreChipText
    {
        get
        {
            if (_costAllocations.Count == 0)
            {
                return "No allocation";
            }

            var totalText = !string.IsNullOrEmpty(CostCentreTotalText)
                ? CostCentreTotalText
                : _costAllocations[0].AmountText;
            return _costAllocations.Count == 1
                ? $"1 centre · {totalText}"
                : $"{_costAllocations.Count} splits · {totalText}";
        }
    }

    /// <summary>
    /// Summed chip amount in the book's formatting, set by the view model when
    /// allocations are assigned; falls back to the first split's text.
    /// </summary>
    public string CostCentreTotalText { get; set; } = string.Empty;

    /// <summary>Detailed annotation, e.g. "CC: Sales (S1) — 5,000.00 · Rent — 2,500.00".</summary>
    public string CostCentreAnnotationText => _costAllocations.Count == 0
        ? string.Empty
        : "CC: " + string.Join(" · ", _costAllocations.Select(allocation => $"{allocation.CentreLabel} — {allocation.AmountText}"));

    /// <summary>Replaces this line's splits and refreshes the chip/annotation.</summary>
    public void SetCostAllocations(IEnumerable<RowAllocation> allocations)
    {
        _costAllocations.Clear();
        _costAllocations.AddRange(allocations);
        NotifyCostCentreChanged();
    }

    /// <summary>Removes every split, returning the line to unallocated.</summary>
    public void ClearCostAllocations()
    {
        if (_costAllocations.Count == 0)
        {
            return;
        }

        _costAllocations.Clear();
        NotifyCostCentreChanged();
    }

    private void NotifyCostCentreChanged()
    {
        OnPropertyChanged(nameof(HasCostAllocations));
        OnPropertyChanged(nameof(CostCentreChipText));
        OnPropertyChanged(nameof(CostCentreAnnotationText));
    }

    // ---- Bill allocation for this line (F11 Bill-wise) ----
    // Magnitudes are stored positive; the sign is applied from Side when the
    // draft is built, so flipping Dr/Cr invalidates the split (see below).

    /// <summary>
    /// One saved bill split on this line: a positive magnitude plus the bill
    /// reference it needs. <see cref="BillNumber"/> is the display number
    /// (new or existing bill); <see cref="NewBillNumber"/> is only set for
    /// New Ref splits, where it becomes the posted bill's number.
    /// </summary>
    public sealed record RowBillAllocation(
        BillAllocationType Type,
        long AmountMinor,
        Guid? BillId,
        string? BillNumber,
        string? NewBillNumber,
        DateOnly? BillDate,
        DateOnly? DueDate,
        string AmountText);

    private readonly List<RowBillAllocation> _billAllocations = [];

    /// <summary>The saved bill splits on this line (empty = unallocated).</summary>
    public IReadOnlyList<RowBillAllocation> BillAllocations => _billAllocations;

    /// <summary>
    /// True while the Bill-wise feature is on and the picked account is
    /// bill-wise; drives the Bill button (and Alt+B).
    /// </summary>
    [ObservableProperty]
    public partial bool ShowBillButton { get; set; }

    public bool HasBillAllocations => _billAllocations.Count > 0;

    /// <summary>Compact chip text: "No bill allocation", a bill number/"On Account", or "n bills".</summary>
    public string BillChipText
    {
        get
        {
            if (_billAllocations.Count == 0)
            {
                return "No bill allocation";
            }

            if (_billAllocations.Count == 1)
            {
                var only = _billAllocations[0];
                return only.Type == BillAllocationType.OnAccount
                    ? "On Account"
                    : !string.IsNullOrWhiteSpace(only.BillNumber)
                        ? only.BillNumber!
                        : "1 bill";
            }

            var totalText = !string.IsNullOrEmpty(BillTotalText)
                ? BillTotalText
                : _billAllocations[0].AmountText;
            return $"{_billAllocations.Count} bills · {totalText}";
        }
    }

    /// <summary>
    /// Summed chip amount in the book's formatting, set by the view model when
    /// allocations are assigned; falls back to the first split's text.
    /// </summary>
    public string BillTotalText { get; set; } = string.Empty;

    /// <summary>Detailed annotation, e.g. "Bill: INV-001 (New Ref) — 5,000.00".</summary>
    public string BillAnnotationText => _billAllocations.Count == 0
        ? string.Empty
        : "Bill: " + string.Join(" · ", _billAllocations.Select(FormatBillAllocation));

    private static string FormatBillAllocation(RowBillAllocation allocation) => allocation.Type switch
    {
        BillAllocationType.NewRef =>
            $"Bill {allocation.BillNumber} (New Ref) — {allocation.AmountText}",
        BillAllocationType.AgainstRef =>
            $"Bill {allocation.BillNumber} (Against Ref) — {allocation.AmountText}",
        _ => $"On Account — {allocation.AmountText}",
    };

    /// <summary>Replaces this line's bill splits and refreshes the chip/annotation.</summary>
    public void SetBillAllocations(IEnumerable<RowBillAllocation> allocations)
    {
        _billAllocations.Clear();
        _billAllocations.AddRange(allocations);
        NotifyBillChanged();
    }

    /// <summary>Removes every bill split, returning the line to unallocated.</summary>
    public void ClearBillAllocations()
    {
        if (_billAllocations.Count == 0)
        {
            return;
        }

        _billAllocations.Clear();
        NotifyBillChanged();
    }

    private void NotifyBillChanged()
    {
        OnPropertyChanged(nameof(HasBillAllocations));
        OnPropertyChanged(nameof(BillChipText));
        OnPropertyChanged(nameof(BillAnnotationText));
    }

    partial void OnAmountInputChanged(string value)
    {
        // Editing the amount invalidates any split that was sized to the old
        // amount; clear it visibly instead of posting a mismatched split.
        if (_costAllocations.Count > 0)
        {
            ClearCostAllocations();
        }

        if (_billAllocations.Count > 0)
        {
            ClearBillAllocations();
        }
    }

    partial void OnSideIndexChanged(int value)
    {
        // A bill split's sign eligibility (especially Against Ref) depends on
        // the side, so flipping Dr/Cr drops the unsaved splits like an
        // amount edit does.
        if (_billAllocations.Count > 0)
        {
            ClearBillAllocations();
        }
    }

    partial void OnFxCurrencyChanged(string value) => NotifyFxChanged();

    partial void OnFxAmountInputChanged(string value) => NotifyFxChanged();

    partial void OnFxRateInputChanged(string value) => NotifyFxChanged();

    partial void OnFxScaleInputChanged(string value) => NotifyFxChanged();

    private void NotifyFxChanged()
    {
        OnPropertyChanged(nameof(HasFx));
        OnPropertyChanged(nameof(FxAnnotationText));
    }
}

/// <summary>The read-only preview of one drafted line, with natural amounts.</summary>
public sealed record JournalPreviewRow(string AccountLabel, string SideText, string AmountText, string Memo, string FxAnnotation = "", string CostCentreAnnotation = "", string BillAnnotation = "");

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
    private bool _suppressDirty;
    private bool _featuresAttached;
    private bool _showAllLineErrors;
    private bool _isDirty;
    private IReadOnlyDictionary<string, CurrencyInfo> _currencies =
        new Dictionary<string, CurrencyInfo>(StringComparer.OrdinalIgnoreCase);
    private bool _interpretingCurrencyPrefix;
    private bool _syncingFxEditor;
    private int _previousFxRateDirection;
    private IReadOnlyList<AccountChoice> _accountChoices = [];
    private BookFeatures _features = BookFeatures.Default;
    private IReadOnlyList<VoucherType> _availableTypes = EntryTypes;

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

    /// <summary>Raised when typing a currency prefix (for example USD 100) opens the FX panel.</summary>
    public event Action? FxEditorAutoOpened;

    public ManualJournalViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
        _features = shell.Features;
        RefreshFeatureSurfaces();
    }

    /// <summary>Subscribes to live F11 changes while the entry page is on screen.</summary>
    public void AttachFeatures()
    {
        if (_featuresAttached)
        {
            return;
        }

        _shell.FeaturesChanged += RefreshFeatureSurfaces;
        _featuresAttached = true;
    }

    /// <summary>Detaches from the singleton shell when the entry page leaves the frame.</summary>
    public void DetachFeatures()
    {
        if (!_featuresAttached)
        {
            return;
        }

        _shell.FeaturesChanged -= RefreshFeatureSurfaces;
        _featuresAttached = false;
    }

    public ObservableCollection<JournalLineRow> Lines { get; } = [];

    public ObservableCollection<JournalPreviewRow> Preview { get; } = [];

    /// <summary>Active posting accounts offered by the account picker.</summary>
    public IReadOnlyList<Account> PostingAccounts { get; private set; } = [];

    /// <summary>
    /// The voucher types the type selector offers; Journal first, so it is the
    /// default. Sales and Purchase disappear while the book's Sales &amp;
    /// Purchase feature is off (existing vouchers are unaffected).
    /// </summary>
    public IReadOnlyList<VoucherType> AvailableTypes
    {
        get => _availableTypes;
        private set
        {
            _availableTypes = value;
            OnPropertyChanged();
        }
    }

    /// <summary>True while the book's Forex feature (F11) is on; drives the per-line FX editor.</summary>
    [ObservableProperty]
    public partial bool IsFxEnabled { get; set; }

    /// <summary>True while the book's Sales &amp; Purchase feature (F11) is on.</summary>
    public bool SalesPurchaseEnabled => _features.SalesPurchaseEnabled;

    /// <summary>True while the book's Cost Centres feature (F11) is on; drives the per-line CC editor.</summary>
    [ObservableProperty]
    public partial bool IsCostCentresEnabled { get; set; }

    /// <summary>True while the book's Bill-wise feature (F11) is on; drives the per-line Bill editor on bill-wise accounts.</summary>
    [ObservableProperty]
    public partial bool IsBillByBillEnabled { get; set; }

    /// <summary>The line whose FX details the editor panel is editing, if any.</summary>
    [ObservableProperty]
    public partial JournalLineRow? SelectedFxRow { get; set; }

    /// <summary>True while the FX editor panel under the lines is open.</summary>
    [ObservableProperty]
    public partial bool IsFxEditorOpen { get; set; }

    /// <summary>Live computed-base preview inside the FX editor.</summary>
    [ObservableProperty]
    public partial string FxPreviewText { get; set; } = string.Empty;

    /// <summary>Validation feedback for the FX editor's Apply actions.</summary>
    [ObservableProperty]
    public partial string FxErrorText { get; set; } = string.Empty;

    /// <summary>Editable base-currency amount for the selected FX line.</summary>
    [ObservableProperty]
    public partial string FxBaseInput { get; set; } = string.Empty;

    /// <summary>Rate direction: 0 = base per 1 foreign, 1 = foreign per 1 base.</summary>
    [ObservableProperty]
    public partial int FxRateDirectionIndex { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> FxRateDirections { get; set; } = [];

    public string FxBaseHeader =>
        $"Base amount ({_settings?.Currency ?? "book currency"})";

    public string FxRateHeader =>
        FxRateDirections.Count > FxRateDirectionIndex
            ? $"Rate ({FxRateDirections[FxRateDirectionIndex]})"
            : "Rate";

    partial void OnFxRateDirectionIndexChanged(int value)
    {
        var previous = _previousFxRateDirection;
        _previousFxRateDirection = value;
        OnPropertyChanged(nameof(FxRateHeader));
        if (_syncingFxEditor || SelectedFxRow is not { } row || previous == value)
        {
            return;
        }

        // Recompute the displayed rate from the easiest inputs (base and foreign
        // amount) when possible; otherwise convert the existing rate reciprocal.
        if (!RecalculateFxRateFromAmounts() &&
            FxConversion.TryParseRate(row.FxRateInput, out var entered))
        {
            var canonical = previous == 0 ? entered : 1m / entered;
            ApplyCanonicalRateToInput(canonical);
        }

        UpdateFxPreview();
    }

    partial void OnFxBaseInputChanged(string value)
    {
        if (_syncingFxEditor || SelectedFxRow is not { } row)
        {
            return;
        }

        _syncingFxEditor = true;
        try
        {
            row.AmountInput = value;
        }
        finally
        {
            _syncingFxEditor = false;
        }

        RecalculateFxRateFromAmounts();
        UpdateFxPreview();
    }

    /// <summary>Title of the FX editor panel, naming the line being edited.</summary>
    public string FxEditorTitle => SelectedFxRow is { } row
        ? $"Foreign currency — line {Math.Max(1, Lines.IndexOf(row) + 1)}" +
          (string.IsNullOrEmpty(row.AccountLabel) ? string.Empty : $" · {row.AccountLabel}")
        : "Foreign currency";

    partial void OnSelectedFxRowChanged(JournalLineRow? value) =>
        OnPropertyChanged(nameof(FxEditorTitle));

    /// <summary>
    /// Applies the shell's current feature flags to this draft: FX buttons,
    /// entry-type choices, and a Sales/Purchase draft falls back to Journal
    /// when the flag turns off underneath it.
    /// </summary>
    private void RefreshFeatureSurfaces()
    {
        var wasDirty = IsDirty;
        _suppressDirty = true;
        try
        {
            _features = _shell.Features;
            IsFxEnabled = _features.FxEnabled;
            IsCostCentresEnabled = _features.CostCentresEnabled;
            IsBillByBillEnabled = _features.BillByBillEnabled;
            OnPropertyChanged(nameof(SalesPurchaseEnabled));
            AvailableTypes = _features.SalesPurchaseEnabled
                ? EntryTypes
                : EntryTypes.Where(type => type is not (VoucherType.Sales or VoucherType.Purchase)).ToList();
            foreach (var row in Lines)
            {
                // Keep the FX button reachable for a populated row even after
                // Forex is switched off so the user can open the editor and Clear FX.
                row.ShowFxButton = IsFxEnabled || row.HasFx;
                row.ShowCcButton = IsCostCentresEnabled;
                row.ShowBillButton = IsBillByBillEnabled && row.IsBillWiseAccount;
                if (!IsCostCentresEnabled)
                {
                    // Hide-only: unsaved draft splits are dropped so posting can
                    // never carry allocations the book no longer accepts. Posted
                    // vouchers are untouched (see Voucher Detail).
                    row.ClearCostAllocations();
                }

                if (!IsBillByBillEnabled)
                {
                    // Hide-only, same as cost centres: unsaved bill splits are
                    // dropped; posted bills/allocations stay as history.
                    row.ClearBillAllocations();
                }
            }

            if (!IsFxEnabled && IsFxEditorOpen)
            {
                IsFxEditorOpen = false;
                SelectedFxRow = null;
            }

            if (!IsAvailableEntryType(SelectedType))
            {
                SelectedType = VoucherType.Journal;
            }
        }
        finally
        {
            _suppressDirty = false;
            IsDirty = wasDirty;
        }

        if (!_loading && _settings is not null)
        {
            Recalculate();
        }
    }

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
        var skippedFx = false;
        var skippedBills = false;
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

            // Per-book F11 flags decide the entry types offered and whether
            // the FX editor exists. The repository is authoritative; the
            // shell cache already applied above covers the first paint.
            try
            {
                _shell.ApplyFeatures(await new BookFeaturesRepository(session).GetAsync());
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                // Keep the shell-cached flags; posting still revalidates.
            }

            RefreshFeatureSurfaces();
            await LoadCurrenciesAsync(session);
            if (!IsAvailableEntryType(SelectedType))
            {
                SelectedType = VoucherType.Journal;
            }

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
                        account.Name,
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

            // Labels for duplicated splits (names only; the dialog reloads its own list).
            var centreLabels = new Dictionary<Guid, string>();
            if (IsCostCentresEnabled && source?.Lines.Any(line => line.CostAllocations is { Count: > 0 }) == true)
            {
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
                    // Labels fall back to ids below; posting revalidates anyway.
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
                for (var i = 0; i < 2; i++)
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
                    var row = new JournalLineRow { Choices = AccountChoices, ShowFxButton = IsFxEnabled, ShowCcButton = IsCostCentresEnabled };
                    row.SetAccount(account);
                    row.ShowBillButton = IsBillByBillEnabled && row.IsBillWiseAccount;
                    if (line.BillAllocations is { Count: > 0 })
                    {
                        // Bill allocations are settlement/creation specific to
                        // the original voucher and are never copied; the user
                        // reallocates with Alt+B on the new draft.
                        skippedBills = true;
                    }
                    row.SideIndex = line.AmountMinor < 0 ? 0 : 1;
                    row.AmountInput = FormatMinor(Math.Abs(line.AmountMinor));
                    row.Memo = line.Memo ?? string.Empty;
                    if (line.FxAmountMinor is long fxMinor && line.FxScale is int fxScale &&
                        !string.IsNullOrWhiteSpace(line.CurrencyCode))
                    {
                        if (IsFxEnabled)
                        {
                            row.FxCurrency = line.CurrencyCode;
                            row.FxAmountInput = new Money(
                                Math.Abs(fxMinor), fxScale, line.CurrencyCode)
                                .Format(CultureInfo.CurrentCulture);
                            row.FxRateInput = line.FxRate ?? string.Empty;
                            row.FxScaleInput = fxScale.ToString(CultureInfo.InvariantCulture);
                        }
                        else
                        {
                            skippedFx = true;
                        }
                    }

                    row.ShowFxButton = IsFxEnabled || row.HasFx;
                    if (IsCostCentresEnabled && line.CostAllocations is { Count: > 0 } splits)
                    {
                        // Copy after the amount is set: amount edits clear splits.
                        row.CostCentreTotalText = FormatMinor(splits.Sum(split => Math.Abs(split.AmountMinor)));
                        row.SetCostAllocations(splits.Select(split => new JournalLineRow.RowAllocation(
                            split.CostCentreId,
                            centreLabels.GetValueOrDefault(split.CostCentreId, $"Cost centre {split.CostCentreId:N}"),
                            Math.Abs(split.AmountMinor),
                            FormatMinor(Math.Abs(split.AmountMinor)))));
                    }
                    AttachRow(row);
                    Lines.Add(row);
                }

                StatusText = $"Duplicating voucher {source.Number} — review the draft before posting.";
                if (skippedFx)
                {
                    StatusText += " Forex is off (F11), so foreign-currency details were not copied.";
                }

                if (skippedBills)
                {
                    StatusText += " Bill allocations were not copied — re-enter them with Alt+B where needed.";
                }
            }

            Recalculate();
            IsDirty = source is not null;
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task LoadCurrenciesAsync(BookSession session)
    {
        IReadOnlyList<CurrencyInfo> currencies;
        try
        {
            currencies = await new CurrencyRepository(session).GetEnabledCurrenciesAsync();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            currencies = CurrencyCatalog.Defaults;
        }

        var map = currencies.ToDictionary(currency => currency.Code, StringComparer.OrdinalIgnoreCase);
        var baseCode = session.Settings.Currency.ToUpperInvariant();
        if (!map.ContainsKey(baseCode))
        {
            map[baseCode] = new CurrencyInfo(
                baseCode,
                CurrencyCatalog.DefaultName(baseCode),
                session.Settings.DecimalPlaces,
                true);
        }

        _currencies = map;
        OnPropertyChanged(nameof(FxBaseHeader));
    }

    private void MarkDirtyIfReady()
    {
        if (!_loading && !_suppressDirty)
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
        if (ReferenceEquals(SelectedFxRow, row))
        {
            IsFxEditorOpen = false;
            SelectedFxRow = null;
        }
        MarkDirtyIfReady();
        Recalculate();
    }

    /// <summary>Opens the FX editor panel for one line (FX button or Alt+X on the line).</summary>
    public void OpenFxEditor(JournalLineRow? row)
    {
        if (row is null || (!IsFxEnabled && !row.HasFx))
        {
            return;
        }

        _syncingFxEditor = true;
        try
        {
            SelectedFxRow = row;
            IsFxEditorOpen = true;
            FxErrorText = string.Empty;
            FxBaseInput = row.AmountInput;
            FxRateDirectionIndex = 0;
            _previousFxRateDirection = 0;
            UpdateFxRateLabels();
        }
        finally
        {
            _syncingFxEditor = false;
        }

        UpdateFxPreview();
    }

    [RelayCommand]
    private void CloseFxEditor()
    {
        _syncingFxEditor = true;
        try
        {
            IsFxEditorOpen = false;
            SelectedFxRow = null;
            FxErrorText = string.Empty;
            FxBaseInput = string.Empty;
        }
        finally
        {
            _syncingFxEditor = false;
        }
    }

    private void UpdateFxRateLabels()
    {
        var foreign = SelectedFxRow?.FxCurrency?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(foreign) || foreign.Length != 3)
        {
            foreign = "foreign";
        }

        var baseCode = _settings?.Currency.ToUpperInvariant() ?? "base";
        FxRateDirections =
        [
            $"1 {foreign} = ? {baseCode}",
            $"1 {baseCode} = ? {foreign}",
        ];
        OnPropertyChanged(nameof(FxRateHeader));
    }

    private decimal DisplayRate(decimal canonicalRate) =>
        FxRateDirectionIndex == 0 ? canonicalRate : 1m / canonicalRate;

    private static string FormatEditableRate(decimal rate) =>
        rate.ToString("0.##########", CultureInfo.InvariantCulture);

    private void ApplyCanonicalRateToInput(decimal canonicalRate)
    {
        if (SelectedFxRow is not { } row || canonicalRate <= 0m)
        {
            return;
        }

        var display = DisplayRate(canonicalRate);
        _syncingFxEditor = true;
        try
        {
            row.FxRateInput = FormatEditableRate(display);
        }
        finally
        {
            _syncingFxEditor = false;
        }
    }

    /// <summary>
    /// Derives the displayed rate from the foreign and base amounts whenever
    /// both are valid, so entering the base amount is enough (no manual rate
    /// arithmetic). Returns true when a rate was set.
    /// </summary>
    private bool RecalculateFxRateFromAmounts()
    {
        if (SelectedFxRow is not { } row || _settings is null || !IsFxEnabled || !row.HasFx)
        {
            return false;
        }

        if (!int.TryParse(row.FxScaleInput.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var scale) ||
            scale is < FxConversion.MinScale or > FxConversion.MaxScale)
        {
            return false;
        }

        if (!AmountExpression.TryEvaluateMinor(
                row.FxAmountInput, scale, CultureInfo.CurrentCulture, out var fxMinor) || fxMinor <= 0)
        {
            return false;
        }

        if (!AmountExpression.TryEvaluateMinor(
                row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var baseMinor) || baseMinor <= 0)
        {
            return false;
        }

        var fxMajor = fxMinor / Money.ScaleFactor(scale);
        var baseMajor = baseMinor / Money.ScaleFactor(_settings.DecimalPlaces);
        if (fxMajor <= 0 || baseMajor <= 0)
        {
            return false;
        }

        var canonicalRate = baseMajor / fxMajor;
        if (canonicalRate <= 0)
        {
            return false;
        }

        try
        {
            ApplyCanonicalRateToInput(canonicalRate);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// Interprets a currency-prefixed amount such as "USD 100" or base-currency
    /// "INR 100". A foreign prefix opens the FX panel with the foreign amount
    /// filled in and leaves the base amount ready to enter; a base prefix simply
    /// becomes the plain amount.
    /// </summary>
    public bool TryInterpretCurrencyPrefix(JournalLineRow row)
    {
        if (_settings is null || _interpretingCurrencyPrefix)
        {
            return false;
        }

        var text = row.AmountInput.Trim();
        if (text.Length < 4)
        {
            return false;
        }

        var letterCount = 0;
        while (letterCount < text.Length && char.IsLetter(text[letterCount]))
        {
            letterCount++;
        }

        if (letterCount != 3)
        {
            return false;
        }

        var code = text[..3].ToUpperInvariant();
        if (!CurrencyCatalog.IsValidCode(code))
        {
            return false;
        }

        if (!char.IsWhiteSpace(text[3]) && !char.IsDigit(text[3]) && text[3] is not ('.' or '+' or '-'))
        {
            return false;
        }

        var tail = text[3..].Trim();
        if (tail.Length == 0)
        {
            return false;
        }

        if (string.Equals(code, _settings.Currency, StringComparison.OrdinalIgnoreCase))
        {
            if (!AmountExpression.TryEvaluateMinor(
                    tail, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var baseMinor) || baseMinor <= 0)
            {
                return false;
            }

            _interpretingCurrencyPrefix = true;
            try
            {
                row.AmountInput = FormatMinor(baseMinor);
            }
            finally
            {
                _interpretingCurrencyPrefix = false;
            }

            return true;
        }

        if (!IsFxEnabled)
        {
            ErrorText = "Forex is turned off for this book (F11). Enable it there to enter a foreign-currency amount.";
            return true;
        }

        if (!_currencies.TryGetValue(code, out var currency))
        {
            ErrorText = $"Currency {code} is not enabled for this book. Add or enable it from Create \u2192 Currency.";
            return true;
        }

        if (!AmountExpression.TryEvaluateMinor(
                tail, currency.DecimalPlaces, CultureInfo.CurrentCulture, out var fxMinor) || fxMinor <= 0)
        {
            ErrorText = $"Enter a positive amount after {code}, for example {code} 100.";
            return true;
        }

        ErrorText = string.Empty;
        _interpretingCurrencyPrefix = true;
        _syncingFxEditor = true;
        try
        {
            row.FxCurrency = code;
            row.FxScaleInput = currency.DecimalPlaces.ToString(CultureInfo.InvariantCulture);
            row.FxAmountInput = new Money(fxMinor, currency.DecimalPlaces, code)
                .Format(CultureInfo.CurrentCulture);
            row.FxRateInput = string.Empty;
            row.AmountInput = string.Empty;
        }
        finally
        {
            _syncingFxEditor = false;
            _interpretingCurrencyPrefix = false;
        }

        OpenFxEditor(row);
        FxPreviewText = $"Enter the base {_settings.Currency} amount for {code} {row.FxAmountInput}; the rate fills automatically.";
        FxEditorAutoOpened?.Invoke();
        return true;
    }

    /// <summary>
    /// Commits the editor's FX details and replaces the line's base amount
    /// with the computed conversion, so the voucher balances in base currency.
    /// </summary>
    [RelayCommand]
    private void ApplyFxToBase()
    {
        if (SelectedFxRow is not { } row || _settings is null)
        {
            return;
        }

        if (!TryParseFxFields(row, out var fx, out var error))
        {
            FxErrorText = error;
            return;
        }

        long computedMinor;
        try
        {
            var signedFx = row.Side == DebitCredit.Debit ? -fx.FxMinor : fx.FxMinor;
            computedMinor = FxConversion.ToBaseMinor(
                signedFx, fx.Scale, fx.Rate, _settings.DecimalPlaces);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or OverflowException)
        {
            FxErrorText = $"That conversion does not fit: {exception.Message}";
            return;
        }

        FxErrorText = string.Empty;
        _syncingFxEditor = true;
        try
        {
            row.FxCurrency = fx.Currency;
            row.FxRateInput = FormatEditableRate(DisplayRate(fx.Rate));
            row.AmountInput = FormatMinor(Math.Abs(computedMinor));
            FxBaseInput = row.AmountInput;
            UpdateFxRateLabels();
        }
        finally
        {
            _syncingFxEditor = false;
        }

        UpdateFxPreview();
    }

    /// <summary>
    /// Commits the editor's FX details but keeps the base amount already on
    /// the line (a bank-statement effective-rate override). The preview names
    /// the difference before the user commits to it.
    /// </summary>
    [RelayCommand]
    private void ApplyFxEnteredBase()
    {
        if (SelectedFxRow is not { } row || _settings is null)
        {
            return;
        }

        if (!TryParseFxFields(row, out var fx, out var error))
        {
            FxErrorText = error;
            return;
        }

        if (!AmountExpression.TryEvaluateMinor(
                row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var minor) ||
            minor <= 0)
        {
            FxErrorText = "Enter the base amount on the line first, or use “Apply computed base”.";
            return;
        }

        FxErrorText = string.Empty;
        _syncingFxEditor = true;
        try
        {
            row.FxCurrency = fx.Currency;
            row.FxRateInput = FormatEditableRate(DisplayRate(fx.Rate));
            FxBaseInput = row.AmountInput;
            UpdateFxRateLabels();
        }
        finally
        {
            _syncingFxEditor = false;
        }

        UpdateFxPreview();
    }

    /// <summary>Removes all FX details from the edited line; the base amount stays.</summary>
    [RelayCommand]
    private void ClearFx()
    {
        if (SelectedFxRow is not { } row)
        {
            return;
        }

        FxErrorText = string.Empty;
        row.ClearFxFields();
        UpdateFxRateLabels();
        UpdateFxPreview();
    }

    private sealed record FxFields(string Currency, long FxMinor, decimal Rate, int Scale);

    /// <summary>
    /// Parses and checks one row's FX editor fields. The returned foreign
    /// minor amount is a positive magnitude; the caller signs it by side.
    /// </summary>
    private bool TryParseFxFields(JournalLineRow row, out FxFields fx, out string error)
    {
        fx = new FxFields(string.Empty, 0, 0m, 0);
        error = string.Empty;
        if (_settings is null)
        {
            error = "Open a book before entering foreign currency details.";
            return false;
        }

        if (!IsFxEnabled)
        {
            error = "Forex is turned off for this book (F11). Enable it there, or clear these FX details.";
            return false;
        }

        var currency = row.FxCurrency.Trim().ToUpperInvariant();
        if (currency.Length != 3 || currency.Any(character => character is < 'A' or > 'Z'))
        {
            error = "Currency must be three letters, for example USD.";
            return false;
        }

        if (string.Equals(currency, _settings.Currency, StringComparison.OrdinalIgnoreCase))
        {
            error = $"A line in the book currency ({_settings.Currency}) cannot carry FX details. Clear FX for a base-currency line.";
            return false;
        }

        if (!int.TryParse(row.FxScaleInput.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var scale) ||
            scale is < FxConversion.MinScale or > FxConversion.MaxScale)
        {
            error = "Foreign decimal places must be a whole number from 0 to 4 (usually 2).";
            return false;
        }

        if (!AmountExpression.TryEvaluateMinor(
                row.FxAmountInput, scale, CultureInfo.CurrentCulture, out var fxMinor) || fxMinor <= 0)
        {
            error = "Enter a positive foreign amount.";
            return false;
        }

        if (!FxConversion.TryParseRate(row.FxRateInput, out var enteredRate))
        {
            error = "Rate must be a positive decimal number. Enter 1 foreign = X base or 1 base = X foreign; the pair stays in sync.";
            return false;
        }

        decimal rate;
        try
        {
            rate = FxRateDirectionIndex == 0 ? enteredRate : 1m / enteredRate;
        }
        catch (OverflowException)
        {
            error = "That reciprocal rate is outside the supported range.";
            return false;
        }

        fx = new FxFields(currency, fxMinor, rate, scale);
        return true;
    }

    /// <summary>Refreshes the FX editor's live preview: computed base, entered base, and any override.</summary>
    private void UpdateFxPreview()
    {
        if (SelectedFxRow is not { } row || _settings is null)
        {
            FxPreviewText = string.Empty;
            return;
        }

        if (!row.HasFx)
        {
            FxPreviewText = "No foreign currency on this line yet. The line posts in the book currency only.";
            return;
        }

        if (!TryParseFxFields(row, out var fx, out var error))
        {
            FxPreviewText = error;
            return;
        }

        long computedMinor;
        try
        {
            var signedFx = row.Side == DebitCredit.Debit ? -fx.FxMinor : fx.FxMinor;
            computedMinor = FxConversion.ToBaseMinor(
                signedFx, fx.Scale, fx.Rate, _settings.DecimalPlaces);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or OverflowException)
        {
            FxPreviewText = $"That conversion does not fit: {exception.Message}";
            return;
        }

        var computed = FormatMinor(Math.Abs(computedMinor));
        var pairText =
            $"1 {fx.Currency} = {FormatEditableRate(fx.Rate)} {_settings.Currency} \u00b7 " +
            $"1 {_settings.Currency} = {FormatEditableRate(1m / fx.Rate)} {fx.Currency}";
        if (AmountExpression.TryEvaluateMinor(
                row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var entered) &&
            entered > 0)
        {
            var enteredText = FormatMinor(entered);
            FxPreviewText = entered == Math.Abs(computedMinor)
                ? $"{pairText} \u2014 {fx.Currency} converts to {computed} {_settings.Currency}; the line amount matches."
                : $"{pairText} \u2014 {fx.Currency} converts to {computed} {_settings.Currency}; the line amount is {enteredText}. " +
                  "Change either amount or the rate to update the pair; the effective rate follows the base amount.";
        }
        else
        {
            FxPreviewText = $"{pairText} \u2014 enter the base {_settings.Currency} amount or apply the computed {computed} {_settings.Currency}.";
        }
    }

    /// <summary>Formats a drafted line's FX fields as one compact annotation, or empty for base lines.</summary>
    private static string FormatFxAnnotation(VoucherLineDraft draft) =>
        draft.CurrencyCode is { Length: > 0 } currency &&
        draft.FxAmountMinor is long fxMinor &&
        draft.FxScale is int scale &&
        !string.IsNullOrWhiteSpace(draft.FxRate)
            ? $"{currency} {new Money(Math.Abs(fxMinor), scale, currency).Format(CultureInfo.CurrentCulture)} @ {draft.FxRate}"
            : string.Empty;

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
                !row.HasFx &&
                !row.HasCostAllocations &&
                !row.HasBillAllocations &&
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

            var draftLine = VoucherDraftFactory.Line(
                row.AccountId.Value,
                row.Side,
                minor,
                string.IsNullOrWhiteSpace(row.Memo) ? null : row.Memo.Trim());

            if (row.HasFx)
            {
                if (!TryParseFxFields(row, out var fx, out var fxError))
                {
                    invalidLineCount++;
                    if (reportError)
                    {
                        lineErrors.Add($"Line {i + 1}: {fxError}");
                    }

                    continue;
                }

                var signedFxMinor = row.Side == DebitCredit.Debit ? -fx.FxMinor : fx.FxMinor;
                draftLine = draftLine with
                {
                    CurrencyCode = fx.Currency,
                    FxRate = FxConversion.FormatRate(fx.Rate),
                    FxAmountMinor = signedFxMinor,
                    FxScale = fx.Scale,
                };
            }

            if (row.HasCostAllocations)
            {
                if (!IsCostCentresEnabled)
                {
                    invalidLineCount++;
                    if (reportError)
                    {
                        lineErrors.Add($"Line {i + 1}: cost centre allocations need the Cost Centres feature (F11). Clear them or turn the feature on.");
                    }

                    continue;
                }

                var allocatedTotal = row.CostAllocations.Sum(allocation => allocation.AmountMinor);
                if (allocatedTotal != minor)
                {
                    invalidLineCount++;
                    if (reportError)
                    {
                        lineErrors.Add($"Line {i + 1}: cost centre splits add up to {FormatMinor(allocatedTotal)}, not the line amount {FormatMinor(minor)}. Reopen the CC editor (Alt+C).");
                    }

                    continue;
                }

                var sign = row.Side == DebitCredit.Debit ? -1L : 1L;
                draftLine = draftLine with
                {
                    CostAllocations = row.CostAllocations
                        .Select(allocation => new CostCentreAllocationInput(allocation.CostCentreId, sign * allocation.AmountMinor))
                        .ToList(),
                };
            }

            var isBillWiseAccount = _accounts.TryGetValue(row.AccountId.Value, out var lineAccount) &&
                                      lineAccount.IsBillWise;
            if (IsBillByBillEnabled && isBillWiseAccount)
            {
                if (!row.HasBillAllocations)
                {
                    invalidLineCount++;
                    if (reportError)
                    {
                        lineErrors.Add($"Line {i + 1}: bill-wise account requires a bill allocation (Alt+B).");
                    }

                    continue;
                }

                var billTotal = row.BillAllocations.Sum(allocation => allocation.AmountMinor);
                if (billTotal != minor)
                {
                    invalidLineCount++;
                    if (reportError)
                    {
                        lineErrors.Add($"Line {i + 1}: bill splits add up to {FormatMinor(billTotal)}, not the line amount {FormatMinor(minor)}. Reopen the Bill editor (Alt+B).");
                    }

                    continue;
                }

                draftLine = draftLine with { BillAllocations = GetSignedBillAllocations(row) };
            }
            else if (row.HasBillAllocations)
            {
                // Stale splits (feature turned off or account changed) must
                // never post; the refresh/account paths clear them, so this
                // is a defensive guard with a clear remedy.
                invalidLineCount++;
                if (reportError)
                {
                    lineErrors.Add($"Line {i + 1}: bill allocations need the Bill-wise feature (F11) and a bill-wise account. Clear them with Alt+B, or turn the feature on.");
                }

                continue;
            }

            drafts.Add(draftLine);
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
        UpdateFxPreview();
        OnPropertyChanged(nameof(FxEditorTitle));
        CanPost = errors.Count == 0 && invalidLineCount == 0 &&
            totals.DifferenceMinor == 0 && drafts.Count >= 2;
        PostCommand.NotifyCanExecuteChanged();
    }

    private void RebuildPreview(List<VoucherLineDraft> drafts)
    {
        Preview.Clear();
        var consumedRows = new HashSet<JournalLineRow>();
        foreach (var draft in drafts)
        {
            var label = _accounts.TryGetValue(draft.AccountId, out var account)
                ? account.Name
                : "(unknown account)";

            // Bill inputs lose the Against Ref bill number (only the id is
            // posted), so the preview annotation comes from the source row
            // that produced this draft.
            var billAnnotation = string.Empty;
            if (draft.BillAllocations is { Count: > 0 })
            {
                var sourceRow = Lines.FirstOrDefault(candidate =>
                    !consumedRows.Contains(candidate) &&
                    candidate.AccountId == draft.AccountId &&
                    candidate.HasBillAllocations &&
                    candidate.BillAllocations.Sum(allocation => allocation.AmountMinor) == Math.Abs(draft.AmountMinor));
                if (sourceRow is not null)
                {
                    consumedRows.Add(sourceRow);
                    billAnnotation = sourceRow.BillAnnotationText;
                }
            }

            Preview.Add(new JournalPreviewRow(
                label,
                draft.AmountMinor < 0 ? "Dr" : "Cr",
                FormatMinor(Math.Abs(draft.AmountMinor)),
                draft.Memo ?? string.Empty,
                FormatFxAnnotation(draft),
                draft.CostAllocations is { Count: > 0 } splits
                    ? "CC: " + string.Join(" · ", splits.Select(split => $"{split.CostCentreId:N} — {FormatMinor(Math.Abs(split.AmountMinor))}"))
                    : string.Empty,
                billAnnotation));
        }
    }

    private void AddRow()
    {
        var row = new JournalLineRow
        {
            Choices = AccountChoices,
            ShowFxButton = IsFxEnabled,
            ShowCcButton = IsCostCentresEnabled,
            ShowBillButton = false,
            SideIndex = Lines.Count % 2 == 0 ? 0 : 1,
        };
        AttachRow(row);
        Lines.Add(row);
    }

    /// <summary>
    /// Parses a row's amount as a positive magnitude for the CC editor.
    /// Returns false (with guidance in <see cref="ErrorText"/>) when the amount
    /// is absent or invalid, so the dialog never opens on a line it cannot split.
    /// </summary>
    public bool TryGetRowAmountMinor(JournalLineRow row, out long amountMinor)
    {
        amountMinor = 0;
        if (!IsCostCentresEnabled)
        {
            ErrorText = "Cost Centres is turned off for this book (F11). Enable it there to split a line across cost centres.";
            return false;
        }

        if (_settings is null ||
            !AmountExpression.TryEvaluateMinor(row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out amountMinor) ||
            amountMinor <= 0)
        {
            ErrorText = "Enter a positive amount on the line first, then press CC (Alt+C) to split it across cost centres.";
            return false;
        }

        return true;
    }

    /// <summary>Stores dialog-approved signed splits on a row as positive magnitudes.</summary>
    public void ApplyCostAllocations(JournalLineRow row, IReadOnlyList<CostCentreAllocationInput> signed, IReadOnlyDictionary<Guid, string> centreLabels)
    {
        row.CostCentreTotalText = FormatMinor(signed.Sum(allocation => Math.Abs(allocation.AmountMinor)));
        row.SetCostAllocations(signed.Select(allocation => new JournalLineRow.RowAllocation(
            allocation.CostCentreId,
            centreLabels.GetValueOrDefault(allocation.CostCentreId, $"Cost centre {allocation.CostCentreId:N}"),
            Math.Abs(allocation.AmountMinor),
            FormatMinor(Math.Abs(allocation.AmountMinor)))));
        MarkDirtyIfReady();
        Recalculate();
    }

    /// <summary>
    /// Parses a row's amount as a positive magnitude for the Bill editor.
    /// Returns false (with guidance in <see cref="ErrorText"/>) when the
    /// feature is off, the account is not bill-wise, or the amount is absent
    /// or invalid, so the dialog never opens on a line it cannot split.
    /// </summary>
    public bool TryGetRowBillAmountMinor(JournalLineRow row, out long amountMinor)
    {
        amountMinor = 0;
        if (!IsBillByBillEnabled)
        {
            ErrorText = "Bill-wise is turned off for this book (F11). Enable it there to allocate a line bill-by-bill.";
            return false;
        }

        if (!row.IsBillWiseAccount)
        {
            ErrorText = "Pick a bill-wise account first — bill allocation (Alt+B) only applies to accounts that maintain bill-by-bill details.";
            return false;
        }

        if (_settings is null ||
            !AmountExpression.TryEvaluateMinor(row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out amountMinor) ||
            amountMinor <= 0)
        {
            ErrorText = "Enter a positive amount on the line first, then press Bill (Alt+B) to allocate it bill-by-bill.";
            return false;
        }

        return true;
    }

    /// <summary>Stores dialog-approved signed bill splits on a row as positive magnitudes.</summary>
    public void ApplyBillAllocations(JournalLineRow row, IReadOnlyList<BillAllocationInput> signed, IReadOnlyDictionary<Guid, string> billLabels)
    {
        row.BillTotalText = FormatMinor(signed.Sum(allocation => Math.Abs(allocation.AmountMinor)));
        row.SetBillAllocations(signed.Select(allocation => new JournalLineRow.RowBillAllocation(
            allocation.Type,
            Math.Abs(allocation.AmountMinor),
            allocation.BillId,
            allocation.Type == BillAllocationType.NewRef
                ? allocation.NewBillNumber
                : allocation.BillId is Guid billId
                    ? billLabels.GetValueOrDefault(billId, $"Bill {billId:N}")
                    : null,
            allocation.Type == BillAllocationType.NewRef ? allocation.NewBillNumber : null,
            allocation.NewBillDate,
            allocation.NewDueDate,
            FormatMinor(Math.Abs(allocation.AmountMinor)))));
        MarkDirtyIfReady();
        Recalculate();
    }

    /// <summary>Signs a row's stored bill splits from its Dr/Cr side for posting.</summary>
    public IReadOnlyList<BillAllocationInput> GetSignedBillAllocations(JournalLineRow row)
    {
        var sign = row.Side == DebitCredit.Debit ? -1L : 1L;
        return row.BillAllocations
            .Select(allocation => allocation.Type switch
            {
                BillAllocationType.NewRef => new BillAllocationInput(
                    allocation.Type,
                    sign * allocation.AmountMinor,
                    null,
                    allocation.NewBillNumber,
                    allocation.BillDate,
                    allocation.DueDate),
                BillAllocationType.AgainstRef => new BillAllocationInput(
                    allocation.Type,
                    sign * allocation.AmountMinor,
                    allocation.BillId),
                _ => new BillAllocationInput(
                    allocation.Type,
                    sign * allocation.AmountMinor),
            })
            .ToList();
    }

    /// <summary>Normalises a typed amount or expression (for example 1200+18%) to money.</summary>
    public void CommitRowAmount(JournalLineRow row)
    {
        if (_settings is null)
        {
            return;
        }

        if (TryInterpretCurrencyPrefix(row))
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
            row.ShowFxButton = IsFxEnabled || row.HasFx;
            row.ShowBillButton = IsBillByBillEnabled && row.IsBillWiseAccount;
            if (!_syncingFxEditor && IsFxEditorOpen && ReferenceEquals(row, SelectedFxRow))
            {
                _syncingFxEditor = true;
                try
                {
                    if (args.PropertyName == nameof(JournalLineRow.FxCurrency))
                    {
                        UpdateFxRateLabels();
                    }
                    else if (args.PropertyName == nameof(JournalLineRow.AmountInput))
                    {
                        FxBaseInput = row.AmountInput;
                    }
                }
                finally
                {
                    _syncingFxEditor = false;
                }

                if (args.PropertyName is nameof(JournalLineRow.AmountInput)
                    or nameof(JournalLineRow.FxAmountInput)
                    or nameof(JournalLineRow.FxScaleInput))
                {
                    RecalculateFxRateFromAmounts();
                }
            }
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
        IsFxEditorOpen = false;
        SelectedFxRow = null;
        FxErrorText = string.Empty;
        FxPreviewText = string.Empty;
        _syncingFxEditor = true;
        try
        {
            FxBaseInput = string.Empty;
        }
        finally
        {
            _syncingFxEditor = false;
        }

        Preview.Clear();
        DrTotalText = CrTotalText = DifferenceText = string.Empty;
        CanPost = false;
        PostCommand.NotifyCanExecuteChanged();
    }

    private string FormatMinor(long minor) => _settings is null
        ? minor.ToString(CultureInfo.CurrentCulture)
        : new Money(minor, _settings.DecimalPlaces, _settings.Currency).Format(CultureInfo.CurrentCulture);

    private bool IsAvailableEntryType(VoucherType type) =>
        Array.IndexOf(EntryTypes, type) >= 0 &&
        (_features.SalesPurchaseEnabled ||
         type is not (VoucherType.Sales or VoucherType.Purchase));

    private static DateOnly ToDate(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.Date);
}
