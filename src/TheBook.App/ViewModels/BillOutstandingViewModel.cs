using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Core.Bills;
using TheBook.Data;
using TheBook.Reports;
using TheBook_App.Services;
using Windows.UI.Text;

namespace TheBook_App.ViewModels;

/// <summary>Account-type filter option for the Bill Outstanding report.</summary>
public sealed record BillAccountTypeOption(string Label, AccountType? AccountType)
{
    public override string ToString() => Label;
}

/// <summary>Ageing-bucket filter option for the Bill Outstanding report.</summary>
public sealed record BillAgeingBucketOption(string Label, BillAgeingBucket? Bucket)
{
    public override string ToString() => Label;
}

/// <summary>One bill (or On Account) display row inside an account section.</summary>
public sealed record BillOutstandingLineRow(
    string BillNumber,
    string BillDateText,
    string DueDateText,
    string AgeingText,
    string OriginalText,
    string OutstandingText,
    string StatusText,
    bool IsOnAccount,
    bool IsSettled,
    bool IsUnreconciled = false)
{
    public FontWeight RowFontWeight =>
        IsOnAccount || IsUnreconciled
            ? Microsoft.UI.Text.FontWeights.SemiBold
            : Microsoft.UI.Text.FontWeights.Normal;

    public double RowOpacity => IsSettled ? 0.65 : 1.0;
}

/// <summary>One account section with its bills, On Account amount, and ageing totals.</summary>
public sealed record BillOutstandingAccountSection(
    string AccountHeader,
    string AccountTypeLabel,
    IReadOnlyList<BillOutstandingLineRow> Rows,
    string OpenBillsText,
    string OnAccountText,
    string NetOutstandingText,
    string TieOutText,
    string AgeingSummaryText);

/// <summary>
/// Bill-by-bill Outstanding &amp; Ageing report backed by <see cref="BillOutstandingService"/>.
/// Defaults to today as the as-of date. When the F11 Bill-wise feature is off,
/// the page explains itself instead of building (posted bills and allocations
/// stay intact on their vouchers).
/// </summary>
public partial class BillOutstandingViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private int _generation;
    private bool _ready;
    private bool _subscribed;
    private BillOutstandingReport? _report;
    private DateOnly _asOfSnapshot;

    public BillOutstandingViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;

        TypeOptions =
        [
            new("All", null),
            new("Receivables (Assets)", AccountType.Asset),
            new("Payables (Liabilities)", AccountType.Liability),
        ];
        BucketOptions =
        [
            new("All buckets", null),
            new(BillAgeingBuckets.DisplayLabel(BillAgeingBucket.NotDue), BillAgeingBucket.NotDue),
            new(BillAgeingBuckets.DisplayLabel(BillAgeingBucket.Days0To30), BillAgeingBucket.Days0To30),
            new(BillAgeingBuckets.DisplayLabel(BillAgeingBucket.Days31To60), BillAgeingBucket.Days31To60),
            new(BillAgeingBuckets.DisplayLabel(BillAgeingBucket.Days61To90), BillAgeingBucket.Days61To90),
            new(BillAgeingBuckets.DisplayLabel(BillAgeingBucket.Over90Days), BillAgeingBucket.Over90Days),
        ];

        SelectedType = TypeOptions[0];
        SelectedBucket = BucketOptions[0];
        Attach();
    }

    public IReadOnlyList<BillAccountTypeOption> TypeOptions { get; }

    public IReadOnlyList<BillAgeingBucketOption> BucketOptions { get; }

    public ObservableCollection<BillOutstandingAccountSection> Sections { get; } = [];

    public bool HasBook => _shell.Session is not null;

    public bool IsBillByBillEnabled => _shell.BillByBillEnabled;

    public Visibility DisabledVisibility =>
        HasBook && !IsBillByBillEnabled ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ContentVisibility =>
        HasBook && IsBillByBillEnabled ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EmptyVisibility => !HasBook ? Visibility.Visible : Visibility.Collapsed;

    public Visibility NoDataVisibility =>
        HasBook && IsBillByBillEnabled && !IsLoading && Sections.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    public Visibility SummaryVisibility =>
        HasBook && IsBillByBillEnabled && _report is not null && Sections.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    public Visibility BucketFilterNoteVisibility =>
        SelectedBucket?.Bucket is not null ? Visibility.Visible : Visibility.Collapsed;

    public bool IsRefreshEnabled => HasBook && IsBillByBillEnabled && !IsLoading;

    public bool IsExportEnabled => HasBook && IsBillByBillEnabled && !IsLoading && _report is not null;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NoDataText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTimeOffset AsOfDate { get; set; } = DateTimeOffset.Now;

    [ObservableProperty]
    public partial BillAccountTypeOption? SelectedType { get; set; }

    [ObservableProperty]
    public partial BillAgeingBucketOption? SelectedBucket { get; set; }

    [ObservableProperty]
    public partial bool IncludeSettled { get; set; }

    [ObservableProperty]
    public partial string GrandOpenBillsText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string GrandOnAccountText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string GrandUnreconciledText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string GrandNetOutstandingText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string GrandTieOutText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AgeingNotDueText { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string Ageing0To30Text { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string Ageing31To60Text { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string Ageing61To90Text { get; set; } = "\u2014";

    [ObservableProperty]
    public partial string AgeingOver90Text { get; set; } = "\u2014";

    public Visibility ErrorTextVisibility =>
        string.IsNullOrWhiteSpace(ErrorText) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility StatusTextVisibility =>
        string.IsNullOrWhiteSpace(StatusText) ? Visibility.Collapsed : Visibility.Visible;

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(ErrorTextVisibility));

    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(StatusTextVisibility));

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsRefreshEnabled));
        OnPropertyChanged(nameof(IsExportEnabled));
        OnPropertyChanged(nameof(NoDataVisibility));
    }

    partial void OnAsOfDateChanged(DateTimeOffset value) => RequestReload();

    partial void OnSelectedTypeChanged(BillAccountTypeOption? value) => RequestReload();

    partial void OnSelectedBucketChanged(BillAgeingBucketOption? value)
    {
        OnPropertyChanged(nameof(BucketFilterNoteVisibility));
        RequestReload();
    }

    partial void OnIncludeSettledChanged(bool value) => RequestReload();

    /// <summary>Subscribes to live F11 feature updates from the shell.</summary>
    public void Attach()
    {
        if (_subscribed)
        {
            return;
        }

        _shell.FeaturesChanged += OnFeaturesChanged;
        _subscribed = true;
    }

    /// <summary>Detaches shell event handlers when leaving the page.</summary>
    public void Detach()
    {
        if (!_subscribed)
        {
            return;
        }

        _shell.FeaturesChanged -= OnFeaturesChanged;
        _subscribed = false;
    }

    private void OnFeaturesChanged()
    {
        NotifyState();
        if (_ready)
        {
            _ = ReloadAsync();
        }
    }

    private void RequestReload()
    {
        if (_ready)
        {
            _ = ReloadAsync();
        }
    }

    /// <summary>First load: defaults the as-of date to today and builds the report.</summary>
    public async Task LoadAsync()
    {
        Attach();

        var session = _shell.Session;
        if (session is null)
        {
            Sections.Clear();
            _report = null;
            NotifyState();
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.Now);
        AsOfDate = new DateTimeOffset(today.Year, today.Month, today.Day, 0, 0, 0, DateTimeOffset.Now.Offset);
        _ready = true;
        NotifyState();
        await ReloadAsync();
    }

    /// <summary>Rebuilds the report for the current filters.</summary>
    [RelayCommand]
    private Task RefreshAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            Sections.Clear();
            _report = null;
            NotifyState();
            return;
        }

        if (!_shell.BillByBillEnabled)
        {
            Sections.Clear();
            _report = null;
            ClearGrandTotals();
            StatusText = string.Empty;
            NoDataText = string.Empty;
            NotifyState();
            return;
        }

        var generation = ++_generation;
        var asOf = DateOnly.FromDateTime(AsOfDate.Date);
        _asOfSnapshot = asOf;
        var typeFilter = SelectedType?.AccountType;
        var bucketFilter = SelectedBucket?.Bucket;
        var includeSettled = IncludeSettled;

        IsLoading = true;
        ErrorText = string.Empty;
        StatusText = "Loading bill outstanding report\u2026";

        try
        {
            var filter = new BillOutstandingFilter(
                AsOf: asOf,
                AccountIds: null,
                AccountType: typeFilter,
                Bucket: bucketFilter,
                IncludeSettled: includeSettled);

            var report = await new BillOutstandingService().BuildAsync(session, asOf, filter);
            if (generation != _generation)
            {
                return;
            }

            _report = report;
            var settings = session.Settings;
            Sections.Clear();
            var billCount = 0;

            foreach (var account in report.Accounts)
            {
                Sections.Add(ToSection(account, settings, bucketFilter));
                billCount += account.Bills.Count;
            }

            UpdateGrandTotals(report, settings, bucketFilter);

            var asOfText = asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            NoDataText = typeFilter is null && bucketFilter is null && !includeSettled
                ? $"No outstanding bills as of {asOfText}."
                : $"No bills match the current filters as of {asOfText}.";

            StatusText =
                $"{report.Accounts.Count} account(s) \u00b7 {billCount} bill(s) \u00b7 As of {asOfText}";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or ArgumentException)
        {
            if (generation == _generation)
            {
                ErrorText = "The bill outstanding report could not be built: " + exception.Message;
                StatusText = string.Empty;
                _report = null;
                Sections.Clear();
                ClearGrandTotals();
            }
        }
        finally
        {
            if (generation == _generation)
            {
                IsLoading = false;
            }

            NotifyState();
        }
    }

    private static BillOutstandingAccountSection ToSection(
        AccountBillOutstandingReportRow account,
        BookSettings settings,
        BillAgeingBucket? bucketFilter)
    {
        var rows = new List<BillOutstandingLineRow>(account.Bills.Count + 1);
        foreach (var bill in account.Bills)
        {
            var isSettled = bill.OpenBalanceMinor == 0;
            var dueText = FormatDate(bill.EffectiveDueDate) + (bill.DueDate is null ? " *" : string.Empty);
            var ageingText = bill.AgeingBucket == BillAgeingBucket.NotDue
                ? BillAgeingBuckets.DisplayLabel(bill.AgeingBucket)
                : $"{BillAgeingBuckets.DisplayLabel(bill.AgeingBucket)} ({bill.OverdueDays}d)";

            rows.Add(new BillOutstandingLineRow(
                BillNumber: bill.BillNumber,
                BillDateText: FormatDate(bill.BillDate),
                DueDateText: dueText,
                AgeingText: ageingText,
                OriginalText: ReportFormatting.Balance(bill.OriginalAmountMinor, settings),
                OutstandingText: ReportFormatting.Balance(bill.OpenBalanceMinor, settings),
                StatusText: isSettled ? "Settled" : "Open",
                IsOnAccount: false,
                IsSettled: isSettled));
        }

        if (account.OnAccountMinor != 0)
        {
            rows.Add(new BillOutstandingLineRow(
                BillNumber: "On Account",
                BillDateText: "\u2014",
                DueDateText: "\u2014",
                AgeingText: "Unbucketed",
                OriginalText: "\u2014",
                OutstandingText: ReportFormatting.Balance(account.OnAccountMinor, settings),
                StatusText: "Unalloc.",
                IsOnAccount: true,
                IsSettled: false));
        }

        if (account.UnreconciledMinor != 0)
        {
            rows.Add(new BillOutstandingLineRow(
                BillNumber: "Unreconciled ledger",
                BillDateText: "\u2014",
                DueDateText: "\u2014",
                AgeingText: "Unbucketed",
                OriginalText: "\u2014",
                OutstandingText: ReportFormatting.Balance(account.UnreconciledMinor, settings),
                StatusText: "Unalloc.",
                IsOnAccount: false,
                IsSettled: false,
                IsUnreconciled: true));
        }

        var openText = ReportFormatting.Balance(account.OpenBillsTotalMinor, settings);
        var onAccountText = ReportFormatting.Balance(account.OnAccountMinor, settings);
        var unreconciledText = ReportFormatting.Balance(account.UnreconciledMinor, settings);
        var netText = ReportFormatting.Balance(account.NetOutstandingMinor, settings);
        var tieOut = bucketFilter is null
            ? $"Open bills {openText} + On Account {onAccountText} + Unreconciled {unreconciledText} = Net outstanding {netText}"
            : $"Filtered open bills ({BillAgeingBuckets.DisplayLabel(bucketFilter.Value)}) {openText} + On Account (unbucketed) {onAccountText} + Unreconciled (unbucketed) {unreconciledText} = Net {netText}";

        var ageing = account.Ageing;
        var ageingSummary =
            $"Not Due: {ReportFormatting.Balance(ageing.NotDueMinor, settings)}   " +
            $"0-30: {ReportFormatting.Balance(ageing.Days0To30Minor, settings)}   " +
            $"31-60: {ReportFormatting.Balance(ageing.Days31To60Minor, settings)}   " +
            $"61-90: {ReportFormatting.Balance(ageing.Days61To90Minor, settings)}   " +
            $"90+: {ReportFormatting.Balance(ageing.Over90DaysMinor, settings)}";

        var typeLabel = account.AccountType switch
        {
            AccountType.Asset => "Receivable \u00b7 Asset",
            AccountType.Liability => "Payable \u00b7 Liability",
            _ => account.AccountType.ToString(),
        };

        return new BillOutstandingAccountSection(
            AccountHeader: $"{account.AccountCode}  {account.AccountName}",
            AccountTypeLabel: typeLabel,
            Rows: rows,
            OpenBillsText: openText,
            OnAccountText: onAccountText,
            NetOutstandingText: netText,
            TieOutText: tieOut,
            AgeingSummaryText: ageingSummary);
    }

    private void UpdateGrandTotals(
        BillOutstandingReport report,
        BookSettings settings,
        BillAgeingBucket? bucketFilter)
    {
        var openText = ReportFormatting.Balance(report.OpenBillsTotalMinor, settings);
        var onAccountText = ReportFormatting.Balance(report.OnAccountTotalMinor, settings);
        var unreconciledText = ReportFormatting.Balance(report.UnreconciledTotalMinor, settings);
        var netText = ReportFormatting.Balance(report.NetOutstandingTotalMinor, settings);

        GrandOpenBillsText = openText;
        GrandOnAccountText = onAccountText;
        GrandUnreconciledText = unreconciledText;
        GrandNetOutstandingText = netText;

        GrandTieOutText = bucketFilter is null
            ? $"Open bills {openText} + On Account {onAccountText} + Unreconciled {unreconciledText} = Net outstanding {netText}"
            : $"Filtered open bills ({BillAgeingBuckets.DisplayLabel(bucketFilter.Value)}) {openText} + On Account (unbucketed) {onAccountText} + Unreconciled (unbucketed) {unreconciledText} = Net {netText}";

        var ageing = report.AgeingTotals;
        AgeingNotDueText = ReportFormatting.Balance(ageing.NotDueMinor, settings);
        Ageing0To30Text = ReportFormatting.Balance(ageing.Days0To30Minor, settings);
        Ageing31To60Text = ReportFormatting.Balance(ageing.Days31To60Minor, settings);
        Ageing61To90Text = ReportFormatting.Balance(ageing.Days61To90Minor, settings);
        AgeingOver90Text = ReportFormatting.Balance(ageing.Over90DaysMinor, settings);
    }

    private void ClearGrandTotals()
    {
        GrandOpenBillsText = "\u2014";
        GrandOnAccountText = "\u2014";
        GrandUnreconciledText = "\u2014";
        GrandNetOutstandingText = "\u2014";
        GrandTieOutText = string.Empty;
        AgeingNotDueText = "\u2014";
        Ageing0To30Text = "\u2014";
        Ageing31To60Text = "\u2014";
        Ageing61To90Text = "\u2014";
        AgeingOver90Text = "\u2014";
    }

    /// <summary>Exports the currently loaded bill outstanding report as CSV (Ctrl+E).</summary>
    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (_report is null || _shell.Session is null)
        {
            return;
        }

        var settings = _shell.Session.Settings;
        var builder = new StringBuilder();
        builder.Append("Account Code,Account Name,Account Type,Bill No.,Bill Date,Due Date,Ageing Bucket,Overdue Days,Original,Original Side,Outstanding,Outstanding Side,Status");
        builder.Append(CsvFormatting.NewLine);

        foreach (var account in _report.Accounts)
        {
            foreach (var bill in account.Bills)
            {
                var (origMag, origSide) = BalanceSide.FromSigned(bill.OriginalAmountMinor);
                var (openMag, openSide) = BalanceSide.FromSigned(bill.OpenBalanceMinor);
                builder
                    .Append(CsvFormatting.Field(account.AccountCode)).Append(',')
                    .Append(CsvFormatting.Field(account.AccountName)).Append(',')
                    .Append(CsvFormatting.Field(account.AccountType.ToString())).Append(',')
                    .Append(CsvFormatting.Field(bill.BillNumber)).Append(',')
                    .Append(CsvFormatting.Date(bill.BillDate)).Append(',')
                    .Append(CsvFormatting.Date(bill.EffectiveDueDate)).Append(',')
                    .Append(CsvFormatting.Field(BillAgeingBuckets.DisplayLabel(bill.AgeingBucket))).Append(',')
                    .Append(bill.OverdueDays.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(CsvFormatting.Amount(origMag, settings.DecimalPlaces)).Append(',')
                    .Append(CsvFormatting.Field(origSide)).Append(',')
                    .Append(CsvFormatting.Amount(openMag, settings.DecimalPlaces)).Append(',')
                    .Append(CsvFormatting.Field(openSide)).Append(',')
                    .Append(bill.OpenBalanceMinor == 0 ? "Settled" : "Open")
                    .Append(CsvFormatting.NewLine);
            }

            if (account.OnAccountMinor != 0)
            {
                var (onAccMag, onAccSide) = BalanceSide.FromSigned(account.OnAccountMinor);
                builder
                    .Append(CsvFormatting.Field(account.AccountCode)).Append(',')
                    .Append(CsvFormatting.Field(account.AccountName)).Append(',')
                    .Append(CsvFormatting.Field(account.AccountType.ToString())).Append(',')
                    .Append("On Account,,,Unbucketed,0,,,")
                    .Append(CsvFormatting.Amount(onAccMag, settings.DecimalPlaces)).Append(',')
                    .Append(CsvFormatting.Field(onAccSide)).Append(',')
                    .Append("Unallocated")
                    .Append(CsvFormatting.NewLine);
            }

            if (account.UnreconciledMinor != 0)
            {
                var (unrecMag, unrecSide) = BalanceSide.FromSigned(account.UnreconciledMinor);
                builder
                    .Append(CsvFormatting.Field(account.AccountCode)).Append(',')
                    .Append(CsvFormatting.Field(account.AccountName)).Append(',')
                    .Append(CsvFormatting.Field(account.AccountType.ToString())).Append(',')
                    .Append("Unreconciled ledger,,,Unbucketed,0,,,")
                    .Append(CsvFormatting.Amount(unrecMag, settings.DecimalPlaces)).Append(',')
                    .Append(CsvFormatting.Field(unrecSide)).Append(',')
                    .Append("Unallocated")
                    .Append(CsvFormatting.NewLine);
            }
        }

        await ReportExport.ExportAsync(
            $"bill-outstanding-{_asOfSnapshot.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            [new ReportExportFormat("CSV files", ".csv", builder.ToString())]);
    }

    private static string FormatDate(DateOnly date) =>
        date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

    private void NotifyState()
    {
        OnPropertyChanged(nameof(HasBook));
        OnPropertyChanged(nameof(IsBillByBillEnabled));
        OnPropertyChanged(nameof(DisabledVisibility));
        OnPropertyChanged(nameof(ContentVisibility));
        OnPropertyChanged(nameof(EmptyVisibility));
        OnPropertyChanged(nameof(NoDataVisibility));
        OnPropertyChanged(nameof(SummaryVisibility));
        OnPropertyChanged(nameof(BucketFilterNoteVisibility));
        OnPropertyChanged(nameof(IsRefreshEnabled));
        OnPropertyChanged(nameof(IsExportEnabled));
    }
}
