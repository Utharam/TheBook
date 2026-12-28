using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;

namespace TheBook_App.ViewModels;

/// <summary>One recent voucher row on the home sheet.</summary>
public sealed record HomeRecentEntry(
    Guid VoucherId,
    string DateText,
    string NarrationText,
    string NumberText,
    string AmountText);

/// <summary>
/// The book home: the accounting equation as of today, the current fiscal
/// year's profit and loss, live contents summaries, and the latest vouchers.
/// Reads only; navigation is requested through the shell.
/// </summary>
public partial class HomeViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private bool _loaded;

    public HomeViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    [ObservableProperty]
    public partial string BookName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FiscalYearText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AsOfText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FiscalYearEndText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LedgerFileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AssetsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LiabilitiesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EquityText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AssetsAccessibleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LiabilitiesAccessibleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EquityAccessibleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BalanceBadgeText { get; set; } = "NO ENTRIES YET";

    /// <summary>The sentence-case balance state, also used as the narrator name.</summary>
    [ObservableProperty]
    public partial string BalanceStateText { get; set; } = "No entries yet";

    [ObservableProperty]
    public partial Visibility InBalanceVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility OutOfBalanceVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility NoEntriesVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string BalanceSheetSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProfitAndLossSummary { get; set; } = string.Empty;

    public string TrialBalanceSummary => "Every account, opening to closing.";

    [ObservableProperty]
    public partial IReadOnlyList<HomeRecentEntry> RecentEntries { get; set; } = [];

    [ObservableProperty]
    public partial bool HasRecentEntries { get; set; }

    /// <summary>True only after a successful load that found no vouchers.</summary>
    [ObservableProperty]
    public partial bool HasNoEntries { get; set; }

    [ObservableProperty]
    public partial string FiscalYearNotice { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility FiscalYearNoticeVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    partial void OnErrorTextChanged(string value) => HasError = value.Length > 0;

    /// <summary>
    /// Loads the home data for the open book. Home is always today and the
    /// current fiscal year, so it loads once per visit and persists nothing.
    /// </summary>
    public async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        ErrorText = string.Empty;

        var session = _shell.Session;
        if (session is null)
        {
            ErrorText = "Open a book to see its home.";
            return;
        }

        try
        {
            var settings = session.Settings;
            var today = DateOnly.FromDateTime(DateTime.Now);
            var fiscalYear = FiscalYear.Range(today, settings.FiscalYearStartMonth);

            var balanceSheet = await new BalanceSheetService().BuildAsync(session, today);
            var profitAndLoss = await new ProfitAndLossService().BuildAsync(
                session,
                fiscalYear.Start,
                today);
            var recent = await new DaybookService().GetRecentAsync(session, 4);
            var accountsById = (await new AccountRepository(session).GetAllAsync())
                .ToDictionary(account => account.Id);

            BookName = settings.Name;
            LedgerFileName = Path.GetFileName(session.Path);
            FiscalYearText = FiscalYearTextFor(today, settings.FiscalYearStartMonth);
            AsOfText = $"As of {today.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}";
            CurrencyText = $"Amounts in {settings.Currency}";
            FiscalYearEndText =
                $"Fiscal year ends {fiscalYear.End.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}";

            AssetsText = ReportFormatting.Amount(balanceSheet.Totals.AssetsMinor, settings);
            LiabilitiesText = ReportFormatting.Amount(balanceSheet.Totals.LiabilitiesMinor, settings);
            EquityText = ReportFormatting.Amount(balanceSheet.Totals.EquityMinor, settings);
            AssetsAccessibleText = $"Assets {AssetsText}";
            LiabilitiesAccessibleText = $"Liabilities {LiabilitiesText}";
            EquityAccessibleText = $"Equity {EquityText}";

            var rows = recent
                .Select(entry => new HomeRecentEntry(
                    entry.VoucherId,
                    entry.Date.Year == today.Year
                        ? entry.Date.ToString("dd MMM", CultureInfo.CurrentCulture)
                        : entry.Date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture),
                    VoucherNarration.For(entry, accountsById),
                    entry.Number,
                    ReportFormatting.Amount(entry.DebitMinor, settings)))
                .ToList();
            var hasEntries = rows.Count > 0;

            // The book's vouchers may all sit in an earlier fiscal year; say so
            // instead of presenting a quiet zero for the current year.
            if (recent.Count > 0 && recent[0].Date < fiscalYear.Start)
            {
                FiscalYearNotice =
                    $"No entries in {FiscalYearText} \u00b7 latest entry " +
                    $"{recent[0].Date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture)}";
                FiscalYearNoticeVisibility = Visibility.Visible;
            }
            else
            {
                FiscalYearNotice = string.Empty;
                FiscalYearNoticeVisibility = Visibility.Collapsed;
            }

            UpdateBalanceState(balanceSheet.Totals, hasEntries, settings);
            UpdateSummaries(balanceSheet.Totals, profitAndLoss.Totals, settings);

            RecentEntries = rows;
            HasRecentEntries = hasEntries;
            HasNoEntries = !hasEntries;
            _loaded = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ErrorText = "The home could not be loaded: " + exception.Message;
        }
    }

    private void UpdateBalanceState(
        BalanceSheetTotals totals,
        bool hasEntries,
        BookSettings settings)
    {
        InBalanceVisibility = Visibility.Collapsed;
        OutOfBalanceVisibility = Visibility.Collapsed;
        NoEntriesVisibility = Visibility.Collapsed;

        if (!hasEntries)
        {
            BalanceBadgeText = "NO ENTRIES YET";
            BalanceStateText = "No entries yet";
            NoEntriesVisibility = Visibility.Visible;
            return;
        }

        if (totals.IsBalanced)
        {
            BalanceBadgeText = "IN BALANCE";
            BalanceStateText = "In balance";
            InBalanceVisibility = Visibility.Visible;
            return;
        }

        var difference = Math.Abs(
            totals.AssetsMinor - totals.LiabilitiesMinor - totals.EquityMinor);
        var amount = ReportFormatting.Amount(difference, settings);
        BalanceBadgeText = $"OUT OF BALANCE BY {amount} \u2192";
        BalanceStateText = $"Out of balance by {amount}";
        OutOfBalanceVisibility = Visibility.Visible;
    }

    private void UpdateSummaries(
        BalanceSheetTotals balanceSheet,
        ProfitAndLossTotals profitAndLoss,
        BookSettings settings)
    {
        BalanceSheetSummary =
            $"Assets {ReportFormatting.Amount(balanceSheet.AssetsMinor, settings)} " +
            $"\u00b7 Liabilities {ReportFormatting.Amount(balanceSheet.LiabilitiesMinor, settings)} " +
            $"\u00b7 Equity {ReportFormatting.Amount(balanceSheet.EquityMinor, settings)}";

        var net = profitAndLoss.NetProfitMinor;
        var netText = net < 0
            ? $"Loss {ReportFormatting.Amount(-net, settings)}"
            : $"Net {ReportFormatting.Amount(net, settings)}";
        ProfitAndLossSummary =
            $"Revenue {ReportFormatting.Amount(profitAndLoss.RevenueMinor, settings)} " +
            $"\u00b7 Expenses {ReportFormatting.Amount(profitAndLoss.ExpensesMinor, settings)} " +
            $"\u00b7 {netText}";
    }

    private static string FiscalYearTextFor(DateOnly today, int startMonth)
    {
        var label = FiscalYear.Label(today, startMonth);
        if (startMonth == 1)
        {
            return $"Fiscal year {label}";
        }

        return $"Fiscal year {label}\u2013{(label + 1) % 100:00}";
    }

    [RelayCommand]
    private void OpenBalanceSheet() => _shell.RequestNavigation("BalanceSheet");

    [RelayCommand]
    private void OpenProfitAndLoss() => _shell.RequestNavigation("ProfitAndLoss");

    [RelayCommand]
    private void OpenTrialBalance() => _shell.RequestNavigation("TrialBalance");

    [RelayCommand]
    private void OpenDaybook() => _shell.RequestNavigation("Daybook");

    [RelayCommand]
    private void OpenLedger() => _shell.RequestNavigation("Ledger");

    [RelayCommand]
    private void OpenFlows() => _shell.RequestNavigation("Flows");

    [RelayCommand]
    private void WriteEntry() => _shell.RequestManualJournal();

    [RelayCommand]
    private void SetOpeningBalances() => _shell.RequestOpeningBalances();

    /// <summary>Opens the detail page for one recent voucher through the shell.</summary>
    public void OpenVoucher(HomeRecentEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _shell.RequestVoucher(entry.VoucherId);
    }
}
