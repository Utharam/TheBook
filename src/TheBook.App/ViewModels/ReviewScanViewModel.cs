using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Data;
using TheBook.Data.Audit;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>One review finding with its dismissal/attestation state for this snapshot.</summary>
public sealed partial class ReviewFindingRow : ObservableObject
{
    public ReviewFindingRow(
        ReviewFinding finding,
        string accountLabel,
        string supportingText,
        string dismissalKey)
    {
        Finding = finding;
        AccountLabel = accountLabel;
        SupportingText = supportingText;
        DismissalKey = dismissalKey;
    }

    public ReviewFinding Finding { get; }

    public string AccountLabel { get; }

    public string SupportingText { get; }

    public string DismissalKey { get; }

    public string KindLabel => Finding.Kind switch
    {
        ReviewFindingKind.DormantAccount => "Dormant account",
        ReviewFindingKind.RecurringStopped => "Recurring stopped",
        ReviewFindingKind.SuddenPatternChange => "Sudden pattern change",
        _ => Finding.Kind.ToString(),
    };

    public string RelevantDateText => Finding.RelevantDate is { } date
        ? date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture)
        : string.Empty;

    [ObservableProperty]
    public partial bool IsDismissed { get; set; }

    [ObservableProperty]
    public partial bool IsAttested { get; set; }

    public bool IsResolved => IsDismissed || IsAttested;

    public string StateText => IsAttested
        ? "Attested"
        : IsDismissed
            ? "Dismissed"
            : string.Empty;

    partial void OnIsDismissedChanged(bool value)
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsResolved));
    }

    partial void OnIsAttestedChanged(bool value)
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsResolved));
    }

    public override string ToString() => $"{AccountLabel} · {KindLabel}";
}

/// <summary>
/// On-demand review scan: dormant accounts, stopped recurring items, and
/// sudden pattern changes. Scanning, dismissing, and recording an attestation
/// never post or modify the ledger; dismissals live in local app data.
/// </summary>
public partial class ReviewScanViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly ReviewDismissalStore _dismissals;
    private readonly List<ReviewFindingRow> _allRows = [];
    private IReadOnlySet<string> _dismissedKeys = new HashSet<string>(StringComparer.Ordinal);
    private bool _loaded;

    public ReviewScanViewModel(ShellViewModel shell, ReviewDismissalStore dismissals)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(dismissals);
        _shell = shell;
        _dismissals = dismissals;
    }

    /// <summary>Raised by the page to record an attestation for one finding.</summary>
    public event Func<ReviewFindingRow, Task<AuditNote?>>? AttestRequested;

    public ObservableCollection<ReviewFindingRow> Findings { get; } = [];

    [ObservableProperty]
    public partial DateTimeOffset AsOfDate { get; set; } = DateTimeOffset.Now;

    [ObservableProperty]
    public partial string DormancyDaysText { get; set; } = "45";

    [ObservableProperty]
    public partial string VariancePercentText { get; set; } = "40";

    [ObservableProperty]
    public partial bool ShowDismissed { get; set; }

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    public bool HasFindings => Findings.Count > 0;

    public bool ShowAllClear =>
        _loaded && !IsScanning && Findings.Count == 0 &&
        _allRows.All(row => !row.IsDismissed && !row.IsAttested);

    public string ThresholdSummary
    {
        get
        {
            var options = new ReviewScanOptions();
            return $"{options.DormancyDays}d dormant · {options.RecurringLookbackMonths}m recurring · " +
                $"+/-{options.VarianceThresholdPercent:0}% variance";
        }
    }

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnShowDismissedChanged(bool value) => RebuildVisible();

    public DateOnly AsOf => DateOnly.FromDateTime(AsOfDate.Date);

    public async Task LoadAsync()
    {
        if (_shell.Session is null)
        {
            ErrorText = "Open a book to run the review scan.";
            _loaded = true;
            return;
        }

        await RunScanAsync();
    }

    [RelayCommand]
    public async Task RunScanAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            ErrorText = "Open a book to run the review scan.";
            return;
        }

        if (!int.TryParse(DormancyDaysText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dormancyDays) ||
            dormancyDays < 1)
        {
            ErrorText = "Dormancy days must be a whole number of at least 1.";
            return;
        }

        if (!decimal.TryParse(
                VariancePercentText,
                NumberStyles.Number,
                CultureInfo.CurrentCulture,
                out var variancePercent) ||
            variancePercent < 0m)
        {
            ErrorText = "Variance percent must be 0 or more.";
            return;
        }

        IsScanning = true;
        ErrorText = string.Empty;
        try
        {
            var defaults = new ReviewScanOptions();
            var options = defaults with
            {
                DormancyDays = dormancyDays,
                VarianceThresholdPercent = variancePercent,
            };
            var asOf = AsOf;
            var findings = await new AuditReviewService(session).ScanAsync(asOf, options);
            var accountsById = (await new AccountRepository(session).GetAllAsync())
                .ToDictionary(account => account.Id);
            _dismissedKeys = await _dismissals.LoadAsync(session.Path);

            _allRows.Clear();
            foreach (var finding in findings)
            {
                var accountLabel = accountsById.TryGetValue(finding.AccountId, out var account)
                    ? $"{account.Code} {account.Name}"
                    : finding.AccountId.ToString("N");
                var key = ReviewDismissalStore.KeyFor(finding);
                var row = new ReviewFindingRow(
                    finding,
                    accountLabel,
                    SupportingText(finding, session.Settings),
                    key)
                {
                    IsDismissed = _dismissedKeys.Contains(key),
                };
                _allRows.Add(row);
            }

            _loaded = true;
            RebuildVisible();
            StatusText = _allRows.Count == 0
                ? $"All clear as of {asOf:dd MMM yyyy}. No dormant accounts, stopped recurring items, or sharp variances found."
                : $"{_allRows.Count} finding{(_allRows.Count == 1 ? string.Empty : "s")} as of {asOf:dd MMM yyyy}. " +
                  "Recording an attestation or dismissing never changes balances.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ErrorText = $"The review scan could not run: {exception.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    /// <summary>Opens the attestation dialog for one finding; on save it resolves the finding.</summary>
    public async Task AttestAsync(ReviewFindingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var session = _shell.Session;
        if (session is null || AttestRequested is null)
        {
            return;
        }

        var saved = await AttestRequested(row);
        if (saved is null)
        {
            return;
        }

        await _dismissals.DismissAsync(session.Path, row.DismissalKey);
        _dismissedKeys = await _dismissals.LoadAsync(session.Path);
        row.IsAttested = true;
        row.IsDismissed = false;
        RebuildVisible();
        StatusText = $"Attestation {saved.Number} recorded for {row.AccountLabel}. Notes never affect balances.";
    }

    public async Task DismissAsync(ReviewFindingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        await _dismissals.DismissAsync(session.Path, row.DismissalKey);
        row.IsDismissed = true;
        RebuildVisible();
    }

    public async Task UndoDismissAsync(ReviewFindingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var session = _shell.Session;
        if (session is null)
        {
            return;
        }

        await _dismissals.UndismissAsync(session.Path, row.DismissalKey);
        row.IsDismissed = false;
        row.IsAttested = false;
        RebuildVisible();
    }

    private void RebuildVisible()
    {
        Findings.Clear();
        foreach (var row in _allRows)
        {
            if (ShowDismissed || (!row.IsDismissed && !row.IsAttested))
            {
                Findings.Add(row);
            }
        }

        OnPropertyChanged(nameof(HasFindings));
        OnPropertyChanged(nameof(ShowAllClear));
    }

    private static string SupportingText(ReviewFinding finding, BookSettings settings)
    {
        static string Date(DateOnly? value) =>
            value?.ToString("dd MMM yyyy", CultureInfo.CurrentCulture) ?? string.Empty;

        return finding.Kind switch
        {
            ReviewFindingKind.DormantAccount =>
                $"Last activity {Date(finding.LastActivityDate)} · {finding.DaysSinceLastActivity} days ago",
            ReviewFindingKind.RecurringStopped =>
                $"Posting in {finding.MonthlyOccurrenceCount} month(s) in the lookback · last activity {Date(finding.LastActivityDate)}",
            ReviewFindingKind.SuddenPatternChange =>
                $"Latest month {ReportFormatting.Amount(finding.LatestMonthTotalMinor ?? 0, settings)} · " +
                $"trailing median {ReportFormatting.Amount((long)Math.Round(finding.TrailingMedianMinor ?? 0m), settings)} · " +
                $"variance {finding.VariancePercent:0.#}%",
            _ => string.Empty,
        };
    }
}
