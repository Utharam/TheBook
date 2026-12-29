using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Reports;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>One month of the dashboard trend, with bar heights scaled to the tallest month.</summary>
public sealed record DashboardMonthRow(
    string Label,
    string RevenueText,
    string ExpensesText,
    string NetText,
    double RevenueBarHeight,
    double ExpensesBarHeight,
    string AccessibleText);

/// <summary>One top-ledger row on the dashboard.</summary>
public sealed record DashboardTopLedgerRow(
    Guid AccountId,
    string Code,
    string Name,
    string TypeText,
    string BalanceText);

/// <summary>One simple totals-based ratio on the dashboard, or its unavailable state.</summary>
public sealed record DashboardRatioRow(string Title, string ValueText, string Note);

/// <summary>One foreign-currency exposure row with a bar width scaled to the largest exposure.</summary>
public sealed record DashboardForexRow(
    string Code,
    string Name,
    string ForeignText,
    string BaseText,
    double BarWidth,
    string AccessibleText);

/// <summary>
/// The Familiar-layout landing screen: balance-sheet and profit-and-loss totals,
/// a six-month trend, the largest ledgers, three simple ratios, and recent
/// entries. Read-only; navigation goes through the shell. Built entirely from
/// <see cref="DashboardService"/> so it works before any other dashboard-adjacent
/// screen exists.
/// </summary>
public partial class DashboardViewModel : ObservableObject
{
    private const double MaxBarHeight = 64;
    private const double MaxForexBarWidth = 180;
    private readonly ShellViewModel _shell;
    private bool _loaded;
    private IReadOnlyList<DashboardForexCurrency> _forexCurrencies = [];
    private BookSettings? _settings;

    public DashboardViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    [ObservableProperty]
    public partial string BookName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PeriodText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AsOfText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AssetsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LiabilitiesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EquityText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RevenueText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExpensesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NetProfitText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BalanceBadgeText { get; set; } = "NO ENTRIES YET";

    [ObservableProperty]
    public partial Visibility InBalanceVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility OutOfBalanceVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility NoEntriesVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial IReadOnlyList<DashboardMonthRow> MonthlyTrend { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DashboardTopLedgerRow> TopLedgers { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DashboardRatioRow> Ratios { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<HomeRecentEntry> RecentEntries { get; set; } = [];

    [ObservableProperty]
    public partial bool HasRecentEntries { get; set; }

    [ObservableProperty]
    public partial bool HasNoEntries { get; set; }

    [ObservableProperty]
    public partial bool HasTopLedgers { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<DashboardForexRow> ForexRows { get; set; } = [];

    public Visibility ForexVisibility =>
        _shell.FxEnabled ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ForexListVisibility =>
        _shell.FxEnabled && ForexRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ForexEmptyVisibility =>
        _shell.FxEnabled && ForexRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Reloads the Forex strip from posted lines, keeping the cached dashboard snapshot.</summary>
    public async Task RefreshForexAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            _settings = null;
            _forexCurrencies = [];
            RefreshForexState();
            return;
        }

        _settings = session.Settings;
        try
        {
            _forexCurrencies = await DashboardService.BuildForexAsync(
                session, DateOnly.FromDateTime(DateTime.Now));
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            _forexCurrencies = [];
        }

        RefreshForexState();
    }

    /// <summary>Re-evaluates the Forex section after F11 or navigation changes.</summary>
    public void RefreshForexState()
    {
        if (_settings is null)
        {
            ForexRows = [];
        }
        else if (!_shell.FxEnabled || _forexCurrencies.Count == 0)
        {
            ForexRows = [];
        }
        else
        {
            var max = _forexCurrencies
                .Select(row => Math.Abs(row.BaseNetMinor))
                .DefaultIfEmpty(0)
                .Max();
            ForexRows = _forexCurrencies.Select(row =>
            {
                var foreignText = FormatForeign(row);
                var baseText = ReportFormatting.Balance(row.BaseNetMinor, _settings);
                var width = max == 0 ? 6 : Math.Max(6, (double)Math.Abs(row.BaseNetMinor) / max * MaxForexBarWidth);
                return new DashboardForexRow(
                    row.Code,
                    row.Name,
                    $"{row.Code} {foreignText}",
                    baseText,
                    width,
                    $"{row.Code} {row.Name}: {foreignText}, base {baseText}");
            }).ToList();
        }

        OnPropertyChanged(nameof(ForexVisibility));
        OnPropertyChanged(nameof(ForexListVisibility));
        OnPropertyChanged(nameof(ForexEmptyVisibility));
    }

    private static string FormatForeign(DashboardForexCurrency row)
    {
        var absolute = Math.Abs(row.ForeignNet);
        var number = absolute.ToString(
            "N" + row.DecimalPlaces.ToString(CultureInfo.InvariantCulture),
            CultureInfo.CurrentCulture);
        return row.ForeignNet < 0 ? $"{number} Dr"
            : row.ForeignNet > 0 ? $"{number} Cr"
            : number;
    }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    public Visibility LoadingVisibility =>
        IsLoading ? Visibility.Visible : Visibility.Collapsed;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(LoadingVisibility));

    partial void OnErrorTextChanged(string value) => HasError = value.Length > 0;

    /// <summary>Loads the snapshot for the open book as of today.</summary>
    public async Task LoadAsync()
    {
        if (_loaded)
        {
            await RefreshForexAsync();
            return;
        }

        IsLoading = true;
        ErrorText = string.Empty;
        var session = _shell.Session;
        if (session is null)
        {
            ErrorText = "Open a book to see its dashboard.";
            IsLoading = false;
            return;
        }

        try
        {
            var settings = session.Settings;
            _settings = settings;
            var today = DateOnly.FromDateTime(DateTime.Now);
            var snapshot = await new DashboardService().BuildAsync(session, today);
            _forexCurrencies = snapshot.ForexCurrencies ?? [];
            var accountsById = (await new TheBook.Data.AccountRepository(session).GetAllAsync())
                .ToDictionary(account => account.Id);

            BookName = settings.Name;
            PeriodText = $"Fiscal year to date \u00b7 {FiscalYearTextFor(today, settings.FiscalYearStartMonth)}";
            AsOfText = $"As of {today.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}";
            CurrencyText = $"Amounts in {settings.Currency}";

            AssetsText = ReportFormatting.Amount(snapshot.BalanceSheet.AssetsMinor, settings);
            LiabilitiesText = ReportFormatting.Amount(snapshot.BalanceSheet.LiabilitiesMinor, settings);
            EquityText = ReportFormatting.Amount(snapshot.BalanceSheet.EquityMinor, settings);
            RevenueText = ReportFormatting.Amount(snapshot.ProfitAndLoss.RevenueMinor, settings);
            ExpensesText = ReportFormatting.Amount(snapshot.ProfitAndLoss.ExpensesMinor, settings);
            var net = snapshot.ProfitAndLoss.NetProfitMinor;
            NetProfitText = net < 0
                ? $"Loss {ReportFormatting.Amount(-net, settings)}"
                : ReportFormatting.Amount(net, settings);

            UpdateBalanceState(snapshot, settings);

            var maxMagnitude = snapshot.MonthlyTrend
                .SelectMany(month => new[] { month.RevenueMinor, month.ExpensesMinor })
                .Select(Math.Abs)
                .DefaultIfEmpty(0)
                .Max();
            MonthlyTrend = snapshot.MonthlyTrend.Select(month => new DashboardMonthRow(
                month.Label,
                ReportFormatting.Amount(month.RevenueMinor, settings),
                ReportFormatting.Amount(month.ExpensesMinor, settings),
                month.NetMinor < 0
                    ? $"Loss {ReportFormatting.Amount(-month.NetMinor, settings)}"
                    : ReportFormatting.Amount(month.NetMinor, settings),
                BarHeight(month.RevenueMinor, maxMagnitude),
                BarHeight(month.ExpensesMinor, maxMagnitude),
                $"{month.Label}: revenue {ReportFormatting.Amount(month.RevenueMinor, settings)}, " +
                $"expenses {ReportFormatting.Amount(month.ExpensesMinor, settings)}")).ToList();

            TopLedgers = snapshot.TopLedgers.Select(ledger => new DashboardTopLedgerRow(
                ledger.AccountId,
                ledger.Code,
                ledger.Name,
                ledger.Type.ToString(),
                ReportFormatting.Balance(ledger.ClosingMinor, settings))).ToList();
            HasTopLedgers = TopLedgers.Count > 0;

            Ratios =
            [
                PercentRatio("Net Profit %", snapshot.Ratios.NetProfitPercent, "Net profit \u00f7 revenue"),
                snapshot.Ratios.DebtToEquity is { } debt
                    ? new DashboardRatioRow(
                        "Debt-to-Equity",
                        debt.ToString("0.00", CultureInfo.CurrentCulture) + " : 1",
                        "Liabilities \u00f7 equity")
                    : new DashboardRatioRow(
                        "Debt-to-Equity", "Not available", "Equity is zero"),
                PercentRatio("Return on Equity %", snapshot.Ratios.ReturnOnEquityPercent, "Net profit \u00f7 equity"),
            ];

            var rows = snapshot.RecentVouchers.Select(entry => new HomeRecentEntry(
                entry.VoucherId,
                entry.Date.Year == today.Year
                    ? entry.Date.ToString("dd MMM", CultureInfo.CurrentCulture)
                    : entry.Date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture),
                VoucherNarration.For(entry, accountsById),
                entry.Number,
                ReportFormatting.Amount(entry.DebitMinor, settings))).ToList();
            RecentEntries = rows;
            HasRecentEntries = rows.Count > 0;
            HasNoEntries = rows.Count == 0;
            RefreshForexState();
            _loaded = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ErrorText = "The dashboard could not be loaded: " + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void UpdateBalanceState(DashboardSnapshot snapshot, BookSettings settings)
    {
        InBalanceVisibility = Visibility.Collapsed;
        OutOfBalanceVisibility = Visibility.Collapsed;
        NoEntriesVisibility = Visibility.Collapsed;

        if (!snapshot.HasEntries)
        {
            BalanceBadgeText = "NO ENTRIES YET";
            NoEntriesVisibility = Visibility.Visible;
            return;
        }

        if (snapshot.BalanceSheet.IsBalanced)
        {
            BalanceBadgeText = "IN BALANCE";
            InBalanceVisibility = Visibility.Visible;
            return;
        }

        var difference = Math.Abs(
            snapshot.BalanceSheet.AssetsMinor
            - snapshot.BalanceSheet.LiabilitiesMinor
            - snapshot.BalanceSheet.EquityMinor);
        BalanceBadgeText = $"OUT OF BALANCE BY {ReportFormatting.Amount(difference, settings)} \u2192";
        OutOfBalanceVisibility = Visibility.Visible;
    }

    private static DashboardRatioRow PercentRatio(string title, decimal? value, string formula) =>
        value is { } percent
            ? new DashboardRatioRow(
                title,
                percent.ToString("0.0", CultureInfo.CurrentCulture) + "%",
                formula)
            : new DashboardRatioRow(title, "Not available", "No revenue or equity yet");

    private static double BarHeight(long amountMinor, long maxMagnitude)
    {
        if (maxMagnitude == 0)
        {
            return 2;
        }

        var scaled = (double)Math.Abs(amountMinor) / maxMagnitude * MaxBarHeight;
        return Math.Max(2, scaled);
    }

    private static string FiscalYearTextFor(DateOnly today, int startMonth)
    {
        var label = FiscalYear.Label(today, startMonth);
        return startMonth == 1
            ? label.ToString(CultureInfo.CurrentCulture)
            : $"{label}\u2013{(label + 1) % 100:00}";
    }

    [RelayCommand]
    private void OpenBalanceSheet() => _shell.RequestNavigation("BalanceSheet");

    [RelayCommand]
    private void OpenProfitAndLoss() => _shell.RequestNavigation("ProfitAndLoss");

    [RelayCommand]
    private void OpenRatios() => _shell.RequestNavigation("Ratios");

    [RelayCommand]
    private void OpenGateway() => _shell.RequestNavigation("Gateway");

    [RelayCommand]
    private void OpenDaybook() => _shell.RequestDaybook();

    [RelayCommand]
    private void OpenFlows() => _shell.RequestNavigation("Flows");

    [RelayCommand]
    private void OpenFlowDesigner() => _shell.RequestNavigation("FlowDesigner");

    [RelayCommand]
    private void OpenBookSettings() => _shell.RequestNavigation("BookSettings");

    [RelayCommand]
    private void OpenSettings() => _shell.RequestNavigation("Settings");

    [RelayCommand]
    private void OpenAccounts() => _shell.RequestNavigation("Accounts");

    [RelayCommand]
    private void OpenReports() => _shell.RequestNavigation("Reports");

    [RelayCommand]
    private void WriteEntry() => _shell.RequestManualJournal();

    [RelayCommand]
    private void SetOpeningBalances() => _shell.RequestOpeningBalances();

    /// <summary>Opens one recent voucher's detail page through the shell.</summary>
    public void OpenVoucher(HomeRecentEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _shell.RequestVoucher(entry.VoucherId);
    }

    /// <summary>Opens the ledger statement for one top ledger through the shell.</summary>
    public void OpenLedger(DashboardTopLedgerRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _shell.RequestLedger(row.AccountId);
    }
}
