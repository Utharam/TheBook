using System.Globalization;
using TheBook.Core;
using static TheBook.Data.ImportExport.Tally.TallyText;

namespace TheBook.Data.ImportExport.Tally;

public static partial class TallyXmlImportPlanner
{
    /// <summary>
    /// Shared streaming planning state: accounts/opening balances are resolved
    /// once from the masters, then vouchers are added one at a time. The same
    /// state backs both the in-memory <see cref="Plan"/> path and streaming
    /// preview/import so the two never drift.
    /// </summary>
    internal sealed class ImportState
    {
        private const int MaxReportedErrors = 500;

        private readonly TallyMasterExport _masters;
        private readonly TallyImportOptions _options;
        private readonly int _decimalPlaces;
        private readonly bool _collectVouchers;
        private readonly bool _streamingPlaceholder;
        private readonly List<string> _errors = [];
        private readonly List<TallyPlannedVoucher> _plannedVouchers = [];
        private readonly List<TallyPlannedAccount> _plannedGroups = [];
        private readonly List<TallyPlannedAccount> _plannedLedgers = [];
        private readonly List<TallyPlannedOpeningLine> _openingLines = [];
        private readonly Dictionary<string, TallyPlannedAccount> _ledgerByRawName =
            new(StringComparer.Ordinal);
        private readonly Dictionary<string, TallyPlannedAccount> _ledgerByNormalizedName =
            new(StringComparer.Ordinal);
        private readonly Dictionary<VoucherType, int> _importedCounts = [];
        private readonly Dictionary<(string TallyType, string Reason), int> _skippedCounts = [];
        private readonly List<(string Raw, string Normalized)> _placeholderCandidates = [];
        private bool _placeholderErrorReported;
        private int _suppressedErrors;

        private readonly long _openingDifferenceMinor;
        private readonly DebitCredit? _openingDifferenceSide;
        private readonly string? _differenceGroupName;
        private readonly string? _differenceLedgerName;
        private readonly bool _differenceAdded;

        public ImportState(
            TallyMasterExport masters,
            TallyImportOptions options,
            HashSet<string>? referencedRawNames = null,
            HashSet<string>? referencedNormalizedNames = null,
            bool collectVouchers = true,
            bool validateBooksStartDate = true)
        {
            ArgumentNullException.ThrowIfNull(masters);
            ArgumentNullException.ThrowIfNull(options);
            _masters = masters;
            _options = options;
            _collectVouchers = collectVouchers;
            _streamingPlaceholder = referencedRawNames is null;
            ValidateOptions(options, _errors, validateBooksStartDate);
            _decimalPlaces = options.DecimalPlaces is >= 0 and <= 4 ? options.DecimalPlaces : 2;
            var names = new DisplayNameRegistry();

            var orderedGroups = OrderAndTypeGroups(masters.Groups, _errors, names);
            foreach (var group in orderedGroups)
            {
                _plannedGroups.Add(new TallyPlannedAccount(
                    group.Code!, group.DisplayName, group.Type!.Value, true, group.Parent?.Code));
            }

            var groupByRawName = new Dictionary<string, GroupInfo>(StringComparer.Ordinal);
            var groupByNormalizedName = new Dictionary<string, GroupInfo>(StringComparer.Ordinal);
            foreach (var group in orderedGroups)
            {
                groupByRawName.TryAdd(group.RawName, group);
                groupByNormalizedName.TryAdd(group.NormalizedName, group);
            }

            var referencedRaw = referencedRawNames ?? [];
            var referencedNormalized = referencedNormalizedNames ?? [];
            var signedOpeningSum = 0m;
            var ledgerNumber = 0;

            foreach (var ledger in masters.Ledgers)
            {
                if (ledger.IsDeleted)
                {
                    continue;
                }

                var rawName = ledger.RawName ?? string.Empty;
                var normalizedName = NormalizeName(rawName);
                var parentName = ledger.ParentName?.Trim() ?? string.Empty;
                var isPlaceholderCandidate =
                    parentName.Length == 0 &&
                    string.Equals(normalizedName, PlaceholderLedgerName, StringComparison.OrdinalIgnoreCase) &&
                    !HasOpeningBalance(ledger.OpeningBalanceText, _decimalPlaces);

                if (isPlaceholderCandidate)
                {
                    if (_streamingPlaceholder)
                    {
                        // With streaming vouchers we cannot know yet whether an
                        // importable voucher references the placeholder, so skip
                        // it silently and report the missing-parent error if a
                        // streaming voucher later references it.
                        _placeholderCandidates.Add((rawName, normalizedName));
                        continue;
                    }

                    if (!referencedRaw.Contains(rawName) &&
                        !referencedNormalized.Contains(normalizedName))
                    {
                        // Reserved, parentless and unused: Tally's own P&L placeholder.
                        continue;
                    }
                }

                if (parentName.Length == 0)
                {
                    AddError($"Ledger '{rawName}': the parent group is missing.");
                    if (isPlaceholderCandidate)
                    {
                        _placeholderErrorReported = true;
                    }

                    continue;
                }

                if (!TryResolveGroup(groupByRawName, groupByNormalizedName, parentName, out var parentGroup))
                {
                    AddError($"Ledger '{rawName}': parent group '{parentName}' was not found.");
                    continue;
                }

                var code = $"L{++ledgerNumber:D3}";
                var account = new TallyPlannedAccount(
                    code, names.Assign(normalizedName), parentGroup.Type!.Value, false, parentGroup.Code!);
                _plannedLedgers.Add(account);
                _ledgerByRawName.TryAdd(rawName, account);
                _ledgerByNormalizedName.TryAdd(normalizedName, account);

                if (string.IsNullOrWhiteSpace(ledger.OpeningBalanceText))
                {
                    continue;
                }

                if (!TryParseAmountMinor(ledger.OpeningBalanceText, _decimalPlaces, out var openingMinor))
                {
                    AddError(
                        $"Ledger '{rawName}': opening balance '{ledger.OpeningBalanceText}' is not a valid " +
                        $"amount at {_decimalPlaces} decimal places.");
                    continue;
                }

                if (openingMinor == 0)
                {
                    continue;
                }

                _openingLines.Add(new TallyPlannedOpeningLine(
                    code,
                    openingMinor < 0 ? DebitCredit.Debit : DebitCredit.Credit,
                    openingMinor < 0 ? -openingMinor : openingMinor));
                signedOpeningSum += openingMinor;
            }

            if (_plannedLedgers.Count == 0)
            {
                AddError(
                    "The masters file contains no Tally ledgers to import. Choose the Tally Masters XML export.");
            }

            if (signedOpeningSum != 0m)
            {
                var magnitude = Math.Abs(signedOpeningSum);
                if (magnitude > long.MaxValue)
                {
                    AddError("The Tally opening balances are too large to import.");
                }
                else
                {
                    _differenceAdded = true;
                    _openingDifferenceMinor = (long)magnitude;
                    var creditExcess = signedOpeningSum > 0m;
                    var differenceType = creditExcess ? AccountType.Asset : AccountType.Liability;
                    _openingDifferenceSide = creditExcess ? DebitCredit.Debit : DebitCredit.Credit;

                    var differenceGroupCode = $"G{orderedGroups.Count + 1:D3}";
                    _differenceGroupName = names.Assign(NormalizeName(DifferenceGroupName));
                    var differenceLedgerCode = $"L{_plannedLedgers.Count + 1:D3}";
                    _differenceLedgerName = names.Assign(NormalizeName(DifferenceLedgerName));

                    _plannedGroups.Add(new TallyPlannedAccount(
                        differenceGroupCode, _differenceGroupName, differenceType, true, null));
                    _plannedLedgers.Add(new TallyPlannedAccount(
                        differenceLedgerCode, _differenceLedgerName, differenceType, false, differenceGroupCode));
                    _openingLines.Add(new TallyPlannedOpeningLine(
                        differenceLedgerCode, _openingDifferenceSide.Value, _openingDifferenceMinor));
                }
            }

            var accounts = new List<TallyPlannedAccount>(_plannedGroups.Count + _plannedLedgers.Count);
            accounts.AddRange(_plannedGroups);
            accounts.AddRange(_plannedLedgers);
            Accounts = accounts;
        }

        public IReadOnlyList<TallyPlannedAccount> Accounts { get; }

        public IReadOnlyList<TallyPlannedOpeningLine> OpeningLines => _openingLines;

        public IReadOnlyList<string> Errors => _errors;

        public int TotalVouchersSeen { get; private set; }

        public DateOnly? EarliestAnyDate { get; private set; }

        public DateOnly? EarliestImportedDate { get; private set; }

        public TallyPlannedVoucher? AddVoucher(TallyVoucherRecord voucher)
        {
            ArgumentNullException.ThrowIfNull(voucher);
            TotalVouchersSeen++;
            UpdateEarliestDates(voucher);

            var typeName = NormalizeName(voucher.TypeName);
            var flagReason = SkipReasonForFlags(voucher);
            if (flagReason is not null)
            {
                Increment(_skippedCounts, (typeName, flagReason));
                return null;
            }

            if (NonAccountingTypes.Contains(typeName))
            {
                Increment(_skippedCounts, (typeName, "Non-accounting"));
                return null;
            }

            if (!TryMapVoucherType(typeName, out var mappedType))
            {
                Increment(_skippedCounts, (typeName, "Unsupported"));
                return null;
            }

            if (_streamingPlaceholder && !_placeholderErrorReported && _placeholderCandidates.Count > 0)
            {
                foreach (var line in voucher.LedgerLines)
                {
                    var ledgerName = line.LedgerName ?? string.Empty;
                    if (ledgerName.Length == 0)
                    {
                        continue;
                    }

                    var normalized = NormalizeName(ledgerName);
                    foreach (var candidate in _placeholderCandidates)
                    {
                        if (string.Equals(ledgerName, candidate.Raw, StringComparison.Ordinal) ||
                            string.Equals(normalized, candidate.Normalized, StringComparison.OrdinalIgnoreCase))
                        {
                            AddError($"Ledger '{candidate.Raw}': the parent group is missing.");
                            _placeholderErrorReported = true;
                            break;
                        }
                    }

                    if (_placeholderErrorReported)
                    {
                        break;
                    }
                }
            }

            var dateText = voucher.DateText?.Trim();
            var hasValidDate = TryParseVoucherDate(dateText, out var date);
            var label = VoucherLabel(
                typeName,
                voucher.VoucherNumber,
                hasValidDate ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : dateText);
            if (!hasValidDate)
            {
                AddError($"{label}: invalid date '{dateText ?? string.Empty}'.");
                return null;
            }

            if (_options.BooksStartDate != DateOnly.MinValue && date < _options.BooksStartDate)
            {
                AddError(
                    $"{label}: date {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} is before " +
                    $"the books start date " +
                    $"{_options.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.");
                return null;
            }

            var lines = new List<TallyPlannedVoucherLine>();
            var lineSum = 0m;
            var hasLineError = false;
            foreach (var line in voucher.LedgerLines)
            {
                var ledgerName = line.LedgerName ?? string.Empty;
                if (!TryParseAmountMinor(line.AmountText, _decimalPlaces, out var amountMinor))
                {
                    AddError(
                        $"{label}: amount '{line.AmountText ?? string.Empty}' for ledger '{ledgerName}' " +
                        $"is not valid at {_decimalPlaces} decimal places.");
                    hasLineError = true;
                    continue;
                }

                if (amountMinor == 0)
                {
                    continue;
                }

                if (!TryResolveLedger(_ledgerByRawName, _ledgerByNormalizedName, ledgerName, out var account))
                {
                    AddError(string.IsNullOrWhiteSpace(ledgerName)
                        ? $"{label}: a ledger line has no ledger name."
                        : $"{label}: ledger '{ledgerName}' was not found in the masters.");
                    hasLineError = true;
                    continue;
                }

                lines.Add(new TallyPlannedVoucherLine(account.Code, amountMinor));
                lineSum += amountMinor;
            }

            if (hasLineError)
            {
                return null;
            }

            if (lines.Count < 2)
            {
                AddError($"{label}: a voucher needs at least two non-zero ledger lines.");
                return null;
            }

            if (lineSum != 0m)
            {
                AddError(
                    $"{label}: voucher lines do not balance " +
                    $"(off by {FormatMinor(Math.Abs(lineSum), _decimalPlaces)}).");
                return null;
            }

            var planned = new TallyPlannedVoucher(
                mappedType,
                date,
                TrimToNull(voucher.Narration),
                ComposeReference(voucher.VoucherNumber, voucher.Reference),
                lines);
            if (_collectVouchers)
            {
                _plannedVouchers.Add(planned);
            }

            _importedCounts[mappedType] = _importedCounts.GetValueOrDefault(mappedType) + 1;
            return planned;
        }

        public string? ResolveTallyCompanyName(string? transactionsCompanyName) =>
            TrimToNull(_masters.CompanyName) ?? TrimToNull(transactionsCompanyName);

        public DateOnly SuggestedBooksStartDate(DateOnly today) =>
            SuggestStartDate(EarliestImportedDate, EarliestAnyDate, today, _options.FiscalYearStartMonth);

        public void ValidateFinalBooksStartDate(DateOnly booksStartDate)
        {
            if (booksStartDate < MinimumBooksStartDate)
            {
                AddBooksStartDateError(booksStartDate, _errors);
            }
        }

        public IReadOnlyList<string> BuildErrors()
        {
            var errors = new List<string>(_errors);
            if (_suppressedErrors > 0)
            {
                errors.Add($"... and {_suppressedErrors.ToString(CultureInfo.InvariantCulture)} more errors.");
            }

            return errors;
        }

        public TallyImportSummary BuildSummary(string? transactionsCompanyName)
        {
            var notes = new List<string>();
            var mastersCompanyName = TrimToNull(_masters.CompanyName);
            var trimmedTransactionsCompany = TrimToNull(transactionsCompanyName);
            var tallyCompanyName = mastersCompanyName ?? trimmedTransactionsCompany;
            if (mastersCompanyName is not null &&
                trimmedTransactionsCompany is not null &&
                !string.Equals(mastersCompanyName, trimmedTransactionsCompany, StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(
                    $"Company name mismatch: the masters file is for '{mastersCompanyName}' but the transactions " +
                    $"file is for '{trimmedTransactionsCompany}'; using '{tallyCompanyName}'.");
            }

            if (_differenceAdded &&
                _differenceLedgerName is not null &&
                _differenceGroupName is not null &&
                _openingDifferenceSide is { } side)
            {
                notes.Add(
                    $"Opening balances did not balance; added a '{_differenceLedgerName}' ledger of " +
                    $"{FormatMinor(_openingDifferenceMinor, _decimalPlaces)} under '{_differenceGroupName}' " +
                    $"as a {side.ToString().ToLowerInvariant()} adjustment.");
            }

            notes.Add(
                "Only accounting ledger entries were imported; inventory details, bill allocations, " +
                "bank instructions, cost centres, GST/e-way-bill data and foreign-currency detail were not stored.");
            if (TotalVouchersSeen == 0)
            {
                notes.Add(
                    "The transactions file contains no vouchers; only groups, ledgers and opening balances " +
                    "will be imported.");
            }

            var importedVouchers = _importedCounts
                .OrderBy(pair => (int)pair.Key)
                .Select(pair => new TallyVoucherCount(pair.Key, pair.Value))
                .ToList();
            var skippedVouchers = _skippedCounts
                .OrderBy(pair => ReasonRank(pair.Key.Reason))
                .ThenBy(pair => pair.Key.TallyType, StringComparer.Ordinal)
                .Select(pair => new TallySkippedVoucherCount(pair.Key.TallyType, pair.Key.Reason, pair.Value))
                .ToList();

            return new TallyImportSummary(
                _plannedGroups.Count,
                _plannedLedgers.Count,
                _openingLines.Count,
                _openingDifferenceMinor,
                _openingDifferenceSide,
                importedVouchers,
                skippedVouchers,
                notes);
        }

        public TallyImportPlan BuildPlan(string? transactionsCompanyName) =>
            new(
                _options,
                ResolveTallyCompanyName(transactionsCompanyName),
                Accounts,
                _openingLines,
                _plannedVouchers,
                BuildSummary(transactionsCompanyName),
                BuildErrors());

        private void AddError(string message)
        {
            if (_errors.Count < MaxReportedErrors)
            {
                _errors.Add(message);
            }
            else
            {
                _suppressedErrors++;
            }
        }

        private void UpdateEarliestDates(TallyVoucherRecord voucher)
        {
            if (!TryParseVoucherDate(voucher.DateText, out var date))
            {
                return;
            }

            if (EarliestAnyDate is null || date < EarliestAnyDate.Value)
            {
                EarliestAnyDate = date;
            }

            if (IsImportableType(voucher) &&
                (EarliestImportedDate is null || date < EarliestImportedDate.Value))
            {
                EarliestImportedDate = date;
            }
        }
    }
}
