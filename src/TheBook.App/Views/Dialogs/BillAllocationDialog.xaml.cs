using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Data;
using TheBook_App.ViewModels;

namespace TheBook_App.Views.Dialogs;

/// <summary>One allocation kind offered by a bill split row.</summary>
public sealed record BillAllocationTypeChoice(BillAllocationType Type, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One open bill offered by an Against Ref split row.</summary>
public sealed record BillChoice(Guid Id, string BillNumber, string DisplayLabel)
{
    public override string ToString() => DisplayLabel;
}

/// <summary>One editable split row in the bill allocation dialog.</summary>
public sealed partial class BillAllocationEditRow : ObservableObject
{
    public BillAllocationEditRow(IReadOnlyList<BillChoice> billOptions, string defaultBillDate)
    {
        BillOptions = billOptions;
        BillDateInput = defaultBillDate;
    }

    public static IReadOnlyList<BillAllocationTypeChoice> TypeOptions { get; } =
    [
        new(BillAllocationType.NewRef, "New Ref"),
        new(BillAllocationType.AgainstRef, "Against Ref"),
        new(BillAllocationType.OnAccount, "On Account"),
    ];

    public IReadOnlyList<BillChoice> BillOptions { get; }

    [ObservableProperty]
    public partial BillAllocationTypeChoice SelectedTypeChoice { get; set; } = TypeOptions[0];

    /// <summary>The allocation kind behind <see cref="SelectedTypeChoice"/>.</summary>
    public BillAllocationType SelectedType => SelectedTypeChoice.Type;

    public bool IsNewRef => SelectedType == BillAllocationType.NewRef;

    public bool IsAgainstRef => SelectedType == BillAllocationType.AgainstRef;

    public bool IsOnAccount => SelectedType == BillAllocationType.OnAccount;

    [ObservableProperty]
    public partial BillChoice? SelectedBill { get; set; }

    [ObservableProperty]
    public partial string AmountInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewBillNumberInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BillDateInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DueDateInput { get; set; } = string.Empty;

    partial void OnSelectedTypeChoiceChanged(BillAllocationTypeChoice value)
    {
        OnPropertyChanged(nameof(SelectedType));
        OnPropertyChanged(nameof(IsNewRef));
        OnPropertyChanged(nameof(IsAgainstRef));
        OnPropertyChanged(nameof(IsOnAccount));
    }
}

/// <summary>
/// Splits one bill-wise journal line across New Ref, Against Ref and
/// On Account bill allocations. Amounts are entered as positive magnitudes
/// and signed from the line's Dr/Cr side, then checked with
/// <see cref="BillAllocationValidator"/> against every posted bill — the
/// same rules (and bill references, as of all postings) that the posting
/// service enforces. Esc cancels via the standard ContentDialog close button.
/// </summary>
public sealed partial class BillAllocationDialog : ContentDialog
{
    private readonly BookSettings _settings;
    private readonly Guid _accountId;
    private readonly long _lineAmountMinor; // positive magnitude
    private readonly bool _isDebit;
    private readonly DateOnly _voucherDate;
    private readonly IReadOnlyDictionary<Guid, BillRef> _refs;
    private readonly IReadOnlyList<BillChoice> _billOptions;
    private readonly ObservableCollection<BillAllocationEditRow> _rows = [];
    private bool _applying;

    private BillAllocationDialog(
        BookSettings settings,
        Guid accountId,
        bool isDebit,
        long lineAmountMinor,
        string lineLabel,
        DateOnly voucherDate,
        IReadOnlyList<BillSummary> openBills,
        IReadOnlyDictionary<Guid, BillRef> refs,
        IReadOnlyList<BillAllocationInput> existing)
    {
        InitializeComponent();
        _settings = settings;
        _accountId = accountId;
        _isDebit = isDebit;
        _lineAmountMinor = lineAmountMinor;
        _voucherDate = voucherDate;
        _refs = refs;

        // A settlement split carries the line's sign, so it can only settle a
        // bill whose open balance has the opposite sign. Same-sign bills are
        // not offered; picking one anyway would fail validation.
        var signedLine = isDebit ? -lineAmountMinor : lineAmountMinor;
        _billOptions = openBills
            .Where(bill => bill.OpenBalanceMinor != 0 && Math.Sign(bill.OpenBalanceMinor) != Math.Sign(signedLine))
            .Select(bill => new BillChoice(
                bill.Id,
                bill.BillNumber,
                $"{bill.BillNumber} · {bill.BillDate:yyyy-MM-dd}" +
                (bill.DueDate is DateOnly due ? $" · Due {due:yyyy-MM-dd}" : string.Empty) +
                $" · Open {Format(Math.Abs(bill.OpenBalanceMinor))} {(bill.OpenBalanceMinor < 0 ? "Dr" : "Cr")}"))
            .ToList();

        LineText.Text = $"{lineLabel} · {Format(lineAmountMinor)} {(isDebit ? "Dr" : "Cr")}";
        RowsList.ItemsSource = _rows;
        NoOpenBillsText.Visibility = _billOptions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var defaultBillDate = voucherDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var allocation in existing)
        {
            var row = NewRow();
            row.SelectedTypeChoice = BillAllocationEditRow.TypeOptions.FirstOrDefault(
                                         choice => choice.Type == allocation.Type)
                                     ?? BillAllocationEditRow.TypeOptions[0];
            row.AmountInput = Format(Math.Abs(allocation.AmountMinor));
            if (allocation.Type == BillAllocationType.NewRef)
            {
                row.NewBillNumberInput = allocation.NewBillNumber ?? string.Empty;
                row.BillDateInput = (allocation.NewBillDate ?? voucherDate)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                row.DueDateInput = allocation.NewDueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                                   ?? string.Empty;
            }
            else if (allocation.Type == BillAllocationType.AgainstRef && allocation.BillId is Guid billId)
            {
                row.SelectedBill = _billOptions.FirstOrDefault(choice => choice.Id == billId)
                                   ?? BillChoiceFromRef(billId);
            }

            _rows.Add(row);
        }

        if (_rows.Count == 0)
        {
            _rows.Add(NewRow());
        }

        foreach (var row in _rows)
        {
            row.PropertyChanged += OnRowChanged;
        }

        PrimaryButtonClick += OnPrimaryButtonClick;
        Opened += (_, _) => RefreshValidation();
        RefreshValidation();
    }

    /// <summary>The signed allocations chosen in the dialog, set only on a valid Apply.</summary>
    public IReadOnlyList<BillAllocationInput>? ResultAllocations { get; private set; }

    /// <summary>Labels (bill id → bill number) for the Against Ref bills chosen.</summary>
    public IReadOnlyDictionary<Guid, string> ResultLabels { get; private set; } = new Dictionary<Guid, string>();

    /// <summary>
    /// Loads the account's open bills and every bill reference (as of all
    /// postings, matching posting validation), shows the dialog, and returns
    /// the signed splits to store — an empty list when the user cleared them,
    /// or null allocations when cancelled.
    /// </summary>
    public static async Task<(IReadOnlyList<BillAllocationInput>? Allocations, IReadOnlyDictionary<Guid, string> Labels)> ShowAsync(
        XamlRoot xamlRoot,
        BookSession session,
        Guid accountId,
        bool isDebit,
        long lineAmountMinor,
        string lineLabel,
        DateOnly voucherDate,
        IReadOnlyList<BillAllocationInput> existing)
    {
        ArgumentNullException.ThrowIfNull(xamlRoot);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(existing);

        var repository = new BillRepository(session);
        var openBills = await repository.GetBillsAsync(accountId, includeSettled: false, asOf: null);
        var refs = await repository.GetAllRefsAsync(asOf: null);

        var dialog = new BillAllocationDialog(
            session.Settings, accountId, isDebit, lineAmountMinor, lineLabel, voucherDate, openBills, refs, existing)
        {
            XamlRoot = xamlRoot,
        };
        await dialog.ShowAsync();
        return (dialog.ResultAllocations, dialog.ResultLabels);
    }

    private BillChoice? BillChoiceFromRef(Guid billId) =>
        _refs.TryGetValue(billId, out var billRef)
            ? new BillChoice(
                billRef.Id,
                billRef.BillNumber,
                $"{billRef.BillNumber} · Open {Format(Math.Abs(billRef.OpenBalanceMinor))} {(billRef.OpenBalanceMinor < 0 ? "Dr" : "Cr")}")
            : null;

    private BillAllocationEditRow NewRow() =>
        new(_billOptions, _voucherDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private void OnAddRowClick(object sender, RoutedEventArgs args)
    {
        var row = NewRow();
        row.PropertyChanged += OnRowChanged;
        _rows.Add(row);
        RefreshValidation();
    }

    private void OnRemoveRowClick(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is BillAllocationEditRow row)
        {
            row.PropertyChanged -= OnRowChanged;
            _rows.Remove(row);
            RefreshValidation();
        }
    }

    private void OnAllOnAccountClick(object sender, RoutedEventArgs args) =>
        ReplaceWithSingle(BillAllocationType.OnAccount);

    private void OnAllNewRefClick(object sender, RoutedEventArgs args) =>
        ReplaceWithSingle(BillAllocationType.NewRef);

    private void ReplaceWithSingle(BillAllocationType type)
    {
        foreach (var row in _rows)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        _rows.Clear();
        var replacement = NewRow();
        replacement.SelectedTypeChoice = BillAllocationEditRow.TypeOptions.First(choice => choice.Type == type);
        replacement.AmountInput = Format(_lineAmountMinor);
        replacement.PropertyChanged += OnRowChanged;
        _rows.Add(replacement);
        RefreshValidation();
    }

    private void OnClearClick(object sender, RoutedEventArgs args)
    {
        foreach (var row in _rows)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        _rows.Clear();
        RefreshValidation();
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        RefreshValidation();

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_applying)
        {
            return;
        }

        if (!TryBuildSigned(out var signed, out var errors))
        {
            args.Cancel = true;
            ShowErrors(errors);
            return;
        }

        _applying = true;
        ResultAllocations = signed;
        ResultLabels = signed
            .Where(allocation => allocation.BillId is Guid)
            .ToDictionary(
                allocation => allocation.BillId!.Value,
                allocation => _billOptions.FirstOrDefault(choice => choice.Id == allocation.BillId)?.BillNumber
                              ?? BillChoiceFromRef(allocation.BillId!.Value)?.BillNumber
                              ?? allocation.BillId!.Value.ToString());
    }

    private bool TryBuildSigned(out IReadOnlyList<BillAllocationInput> signed, out List<string> errors)
    {
        signed = [];
        errors = [];
        if (_rows.Count == 0)
        {
            return true; // cleared allocations
        }

        var sign = _isDebit ? -1L : 1L;
        var inputs = new List<BillAllocationInput>();
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (!AmountExpression.TryEvaluateMinor(row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var minor) || minor <= 0)
            {
                errors.Add($"Split {i + 1}: enter a positive amount.");
                continue;
            }

            switch (row.SelectedType)
            {
                case BillAllocationType.NewRef:
                    var number = row.NewBillNumberInput.Trim();
                    if (number.Length == 0)
                    {
                        errors.Add($"Split {i + 1}: enter a bill number for the new bill.");
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(row.BillDateInput) ||
                        !DateInput.TryParse(row.BillDateInput, _voucherDate, _voucherDate, out var billDate))
                    {
                        errors.Add($"Split {i + 1}: enter the bill date (yyyy-MM-dd).");
                        continue;
                    }

                    DateOnly? dueDate = null;
                    if (!string.IsNullOrWhiteSpace(row.DueDateInput))
                    {
                        if (!DateInput.TryParse(row.DueDateInput, _voucherDate, billDate, out var parsedDue))
                        {
                            errors.Add($"Split {i + 1}: enter the due date as yyyy-MM-dd, or leave it blank.");
                            continue;
                        }

                        dueDate = parsedDue;
                        if (dueDate.Value < billDate)
                        {
                            errors.Add($"Split {i + 1}: due date cannot be earlier than the bill date.");
                            continue;
                        }
                    }

                    inputs.Add(new BillAllocationInput(
                        BillAllocationType.NewRef, sign * minor, null, number, billDate, dueDate));
                    break;

                case BillAllocationType.AgainstRef:
                    if (row.SelectedBill is null)
                    {
                        errors.Add($"Split {i + 1}: choose an open bill to settle, or remove the row.");
                        continue;
                    }

                    inputs.Add(new BillAllocationInput(
                        BillAllocationType.AgainstRef, sign * minor, row.SelectedBill.Id));
                    break;

                case BillAllocationType.OnAccount:
                    inputs.Add(new BillAllocationInput(BillAllocationType.OnAccount, sign * minor));
                    break;
            }
        }

        if (errors.Count > 0)
        {
            return false;
        }

        var signedLine = _isDebit ? -_lineAmountMinor : _lineAmountMinor;
        var validation = BillAllocationValidator.Validate(_accountId, signedLine, inputs, _refs);
        if (!validation.IsValid)
        {
            errors.AddRange(validation.Errors);
            return false;
        }

        signed = inputs;
        return true;
    }

    private void RefreshValidation()
    {
        if (AllocatedText is null || RemainingText is null)
        {
            return;
        }

        long allocated = 0;
        foreach (var row in _rows)
        {
            if (AmountExpression.TryEvaluateMinor(row.AmountInput, _settings.DecimalPlaces, CultureInfo.CurrentCulture, out var minor) && minor > 0)
            {
                allocated += minor;
            }
        }

        AllocatedText.Text = Format(allocated);
        RemainingText.Text = Format(_lineAmountMinor - allocated);
        RemainingText.Foreground = allocated == _lineAmountMinor
            ? (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.InkBrush"]
            : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TheBook.DangerBrush"];

        if (TryBuildSigned(out _, out var errors))
        {
            ErrorText.Visibility = Visibility.Collapsed;
            IsPrimaryButtonEnabled = true;
        }
        else
        {
            IsPrimaryButtonEnabled = false;
            if (errors.Count > 0 && _rows.Count > 0)
            {
                ShowErrors(errors);
            }
        }
    }

    private void ShowErrors(IReadOnlyList<string> errors)
    {
        ErrorText.Text = string.Join("\n", errors);
        ErrorText.Visibility = Visibility.Visible;
    }

    private string Format(long minor) =>
        new Money(minor, _settings.DecimalPlaces, _settings.Currency).Format(CultureInfo.CurrentCulture);
}
