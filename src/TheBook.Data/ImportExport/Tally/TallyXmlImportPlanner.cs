using System.Globalization;
using System.Text;
using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Pure mapping, validation, and option defaults from Tally XML source records
/// to a book import plan. Nothing is written here, so the same source data and
/// options always produce the same plan, errors, and summary.
/// </summary>
public static class TallyXmlImportPlanner
{
    private const string FallbackCompanyName = "Imported Tally Company";
    private const string FallbackCurrency = "INR";
    private const string PlaceholderLedgerName = "Profit & Loss A/c";
    private const string DifferenceGroupName = "Opening Difference";
    private const string DifferenceLedgerName = "Difference in Opening Balance";
    private static readonly DateOnly MinimumBooksStartDate = new(1900, 1, 1);

    private static readonly HashSet<string> NonAccountingTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Memorandum",
        "Reversing Journal",
        "Sales Order",
        "Purchase Order",
        "Delivery Note",
        "Receipt Note",
        "Rejections In",
        "Rejections Out",
        "Physical Stock",
        "Stock Journal",
    };

    private static readonly string[] SkipReasonOrder =
    [
        "Optional",
        "Void",
        "Deleted",
        "Cancelled",
        "Opening balance",
        "Non-accounting",
        "Unsupported",
    ];

    /// <summary>
    /// Suggests book settings from the export: company name from the masters or
    /// transactions, a recognized masters currency or INR, decimals from the
    /// masters currency, fiscal year starting in April for INR and January
    /// otherwise, and the earliest imported supported voucher date, then any
    /// valid voucher date, then the first day of the current fiscal year.
    /// </summary>
    public static TallyImportOptions SuggestOptions(
        TallyMasterExport masters, TallyVoucherExport transactions, DateOnly? today = null)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentNullException.ThrowIfNull(transactions);

        var bookName = ResolveCompanyName(masters, transactions) ?? FallbackCompanyName;
        var currency = NormalizeCurrency(masters.BaseCurrencyCode);
        var decimalPlaces = masters.BaseCurrencyDecimals is >= 0 and <= 4
            ? masters.BaseCurrencyDecimals.Value
            : 2;
        var fiscalMonth = string.Equals(currency, "INR", StringComparison.OrdinalIgnoreCase) ? 4 : 1;
        var currentDate = today ?? DateOnly.FromDateTime(DateTime.Today);
        var booksStartDate = SuggestBooksStartDate(transactions, currentDate, fiscalMonth);

        return new TallyImportOptions(bookName, currency, decimalPlaces, fiscalMonth, booksStartDate);
    }

    /// <summary>
    /// Builds the complete dry-run plan. Fatal user-facing problems are
    /// returned in <see cref="TallyImportPlan.Errors"/> rather than thrown, so
    /// the review dialog can show every issue at once.
    /// </summary>
    public static TallyImportPlan Plan(
        TallyMasterExport masters, TallyVoucherExport transactions, TallyImportOptions options)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentNullException.ThrowIfNull(transactions);
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();
        ValidateOptions(options, errors);
        var notes = new List<string>();
        var mastersCompanyName = TrimToNull(masters.CompanyName);
        var transactionsCompanyName = TrimToNull(transactions.CompanyName);
        var tallyCompanyName = mastersCompanyName ?? transactionsCompanyName;
        if (mastersCompanyName is not null &&
            transactionsCompanyName is not null &&
            !string.Equals(mastersCompanyName, transactionsCompanyName, StringComparison.OrdinalIgnoreCase))
        {
            notes.Add(
                $"Company name mismatch: the masters file is for '{mastersCompanyName}' but the transactions " +
                $"file is for '{transactionsCompanyName}'; using '{tallyCompanyName}'.");
        }

        var decimalPlaces = options.DecimalPlaces is >= 0 and <= 4 ? options.DecimalPlaces : 2;
        var names = new DisplayNameRegistry();

        var orderedGroups = OrderAndTypeGroups(masters.Groups, errors, names);
        var plannedGroups = new List<TallyPlannedAccount>(orderedGroups.Count + 1);
        foreach (var group in orderedGroups)
        {
            plannedGroups.Add(new TallyPlannedAccount(
                group.Code!, group.DisplayName, group.Type!.Value, true, group.Parent?.Code));
        }

        var groupByRawName = new Dictionary<string, GroupInfo>(StringComparer.Ordinal);
        var groupByNormalizedName = new Dictionary<string, GroupInfo>(StringComparer.Ordinal);
        foreach (var group in orderedGroups)
        {
            groupByRawName.TryAdd(group.RawName, group);
            groupByNormalizedName.TryAdd(group.NormalizedName, group);
        }

        var (referencedRawNames, referencedNormalizedNames) = CollectReferencedLedgerNames(transactions);

        var plannedLedgers = new List<TallyPlannedAccount>();
        var openingLines = new List<TallyPlannedOpeningLine>();
        var ledgerByRawName = new Dictionary<string, TallyPlannedAccount>(StringComparer.Ordinal);
        var ledgerByNormalizedName = new Dictionary<string, TallyPlannedAccount>(StringComparer.Ordinal);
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

            if (parentName.Length == 0 &&
                string.Equals(normalizedName, PlaceholderLedgerName, StringComparison.OrdinalIgnoreCase) &&
                !HasOpeningBalance(ledger.OpeningBalanceText, decimalPlaces) &&
                !referencedRawNames.Contains(rawName) &&
                !referencedNormalizedNames.Contains(normalizedName))
            {
                // Reserved, parentless and unused: Tally's own P&L placeholder.
                continue;
            }

            if (parentName.Length == 0)
            {
                errors.Add($"Ledger '{rawName}': the parent group is missing.");
                continue;
            }

            if (!TryResolveGroup(groupByRawName, groupByNormalizedName, parentName, out var parentGroup))
            {
                errors.Add($"Ledger '{rawName}': parent group '{parentName}' was not found.");
                continue;
            }

            var code = $"L{++ledgerNumber:D3}";
            var account = new TallyPlannedAccount(
                code, names.Assign(normalizedName), parentGroup.Type!.Value, false, parentGroup.Code!);
            plannedLedgers.Add(account);
            ledgerByRawName.TryAdd(rawName, account);
            ledgerByNormalizedName.TryAdd(normalizedName, account);

            if (string.IsNullOrWhiteSpace(ledger.OpeningBalanceText))
            {
                continue;
            }

            if (!TryParseAmountMinor(ledger.OpeningBalanceText, decimalPlaces, out var openingMinor))
            {
                errors.Add(
                    $"Ledger '{rawName}': opening balance '{ledger.OpeningBalanceText}' is not a valid " +
                    $"amount at {decimalPlaces} decimal places.");
                continue;
            }

            if (openingMinor == 0)
            {
                continue;
            }

            openingLines.Add(new TallyPlannedOpeningLine(
                code,
                openingMinor < 0 ? DebitCredit.Debit : DebitCredit.Credit,
                openingMinor < 0 ? -openingMinor : openingMinor));
            signedOpeningSum += openingMinor;
        }

        if (plannedLedgers.Count == 0)
        {
            errors.Add(
                "The masters file contains no Tally ledgers to import. Choose the Tally Masters XML export.");
        }

        long openingDifferenceMinor = 0;
        DebitCredit? openingDifferenceSide = null;

        if (signedOpeningSum != 0m)
        {
            var magnitude = Math.Abs(signedOpeningSum);
            if (magnitude > long.MaxValue)
            {
                errors.Add("The Tally opening balances are too large to import.");
            }
            else
            {
                openingDifferenceMinor = (long)magnitude;
                var creditExcess = signedOpeningSum > 0m;
                var differenceType = creditExcess ? AccountType.Asset : AccountType.Liability;
                openingDifferenceSide = creditExcess ? DebitCredit.Debit : DebitCredit.Credit;

                var differenceGroupCode = $"G{orderedGroups.Count + 1:D3}";
                var differenceGroupName = names.Assign(NormalizeName(DifferenceGroupName));
                var differenceLedgerCode = $"L{plannedLedgers.Count + 1:D3}";
                var differenceLedgerName = names.Assign(NormalizeName(DifferenceLedgerName));

                plannedGroups.Add(new TallyPlannedAccount(
                    differenceGroupCode, differenceGroupName, differenceType, true, null));
                plannedLedgers.Add(new TallyPlannedAccount(
                    differenceLedgerCode, differenceLedgerName, differenceType, false, differenceGroupCode));
                openingLines.Add(new TallyPlannedOpeningLine(
                    differenceLedgerCode, openingDifferenceSide.Value, openingDifferenceMinor));

                notes.Add(
                    $"Opening balances did not balance; added a '{differenceLedgerName}' ledger of " +
                    $"{FormatMinor(openingDifferenceMinor, decimalPlaces)} under '{differenceGroupName}' " +
                    $"as a {openingDifferenceSide.Value.ToString().ToLowerInvariant()} adjustment.");
            }
        }

        notes.Add(
            "Only accounting ledger entries were imported; inventory details, bill allocations, " +
            "bank instructions, cost centres, GST/e-way-bill data and foreign-currency detail were not stored.");
        if (transactions.Vouchers.Count == 0)
        {
            notes.Add(
                "The transactions file contains no vouchers; only groups, ledgers and opening balances " +
                "will be imported.");
        }

        var plannedVouchers = new List<TallyPlannedVoucher>();
        var importedCounts = new Dictionary<VoucherType, int>();
        var skippedCounts = new Dictionary<(string TallyType, string Reason), int>();

        foreach (var voucher in transactions.Vouchers)
        {
            var typeName = NormalizeName(voucher.TypeName);
            var flagReason = SkipReasonForFlags(voucher);
            if (flagReason is not null)
            {
                Increment(skippedCounts, (typeName, flagReason));
                continue;
            }

            if (NonAccountingTypes.Contains(typeName))
            {
                Increment(skippedCounts, (typeName, "Non-accounting"));
                continue;
            }

            if (!TryMapVoucherType(typeName, out var mappedType))
            {
                Increment(skippedCounts, (typeName, "Unsupported"));
                continue;
            }

            var dateText = voucher.DateText?.Trim();
            var hasValidDate = TryParseVoucherDate(dateText, out var date);
            var label = VoucherLabel(
                typeName,
                voucher.VoucherNumber,
                hasValidDate ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : dateText);
            if (!hasValidDate)
            {
                errors.Add($"{label}: invalid date '{dateText ?? string.Empty}'.");
                continue;
            }

            if (date < options.BooksStartDate)
            {
                errors.Add(
                    $"{label}: date {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} is before " +
                    $"the books start date " +
                    $"{options.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.");
                continue;
            }

            var lines = new List<TallyPlannedVoucherLine>();
            var lineSum = 0m;
            var hasLineError = false;
            foreach (var line in voucher.LedgerLines)
            {
                var ledgerName = line.LedgerName ?? string.Empty;
                if (!TryParseAmountMinor(line.AmountText, decimalPlaces, out var amountMinor))
                {
                    errors.Add(
                        $"{label}: amount '{line.AmountText ?? string.Empty}' for ledger '{ledgerName}' " +
                        $"is not valid at {decimalPlaces} decimal places.");
                    hasLineError = true;
                    continue;
                }

                if (amountMinor == 0)
                {
                    continue;
                }

                if (!TryResolveLedger(ledgerByRawName, ledgerByNormalizedName, ledgerName, out var account))
                {
                    errors.Add(string.IsNullOrWhiteSpace(ledgerName)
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
                continue;
            }

            if (lines.Count < 2)
            {
                errors.Add($"{label}: a voucher needs at least two non-zero ledger lines.");
                continue;
            }

            if (lineSum != 0m)
            {
                errors.Add(
                    $"{label}: voucher lines do not balance " +
                    $"(off by {FormatMinor(Math.Abs(lineSum), decimalPlaces)}).");
                continue;
            }

            plannedVouchers.Add(new TallyPlannedVoucher(
                mappedType,
                date,
                TrimToNull(voucher.Narration),
                ComposeReference(voucher.VoucherNumber, voucher.Reference),
                lines));
            importedCounts[mappedType] = importedCounts.GetValueOrDefault(mappedType) + 1;
        }

        var accounts = new List<TallyPlannedAccount>(plannedGroups.Count + plannedLedgers.Count);
        accounts.AddRange(plannedGroups);
        accounts.AddRange(plannedLedgers);

        var importedVouchers = importedCounts
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new TallyVoucherCount(pair.Key, pair.Value))
            .ToList();
        var skippedVouchers = skippedCounts
            .OrderBy(pair => ReasonRank(pair.Key.Reason))
            .ThenBy(pair => pair.Key.TallyType, StringComparer.Ordinal)
            .Select(pair => new TallySkippedVoucherCount(pair.Key.TallyType, pair.Key.Reason, pair.Value))
            .ToList();

        var summary = new TallyImportSummary(
            plannedGroups.Count,
            plannedLedgers.Count,
            openingLines.Count,
            openingDifferenceMinor,
            openingDifferenceSide,
            importedVouchers,
            skippedVouchers,
            notes);

        return new TallyImportPlan(
            options,
            tallyCompanyName,
            accounts,
            openingLines,
            plannedVouchers,
            summary,
            errors);
    }

    private static List<GroupInfo> OrderAndTypeGroups(
        IReadOnlyList<TallyGroupRecord> sourceGroups,
        List<string> errors,
        DisplayNameRegistry names)
    {
        var infos = new List<GroupInfo>();
        var byRawName = new Dictionary<string, GroupInfo>(StringComparer.Ordinal);
        var byNormalizedName = new Dictionary<string, GroupInfo>(StringComparer.Ordinal);

        foreach (var record in sourceGroups)
        {
            if (record.IsDeleted)
            {
                continue;
            }

            var rawName = record.RawName ?? string.Empty;
            var normalizedName = NormalizeName(rawName);
            var info = new GroupInfo(record, rawName, normalizedName);
            infos.Add(info);
            byRawName.TryAdd(rawName, info);
            byNormalizedName.TryAdd(normalizedName, info);
        }

        foreach (var info in infos)
        {
            var parentName = info.Record.ParentName?.Trim() ?? string.Empty;
            if (parentName.Length == 0)
            {
                continue;
            }

            if (byRawName.TryGetValue(parentName, out var parent) ||
                byNormalizedName.TryGetValue(NormalizeName(parentName), out parent))
            {
                info.Parent = parent;
            }
            else
            {
                info.ParentName = parentName;
                info.ParentMissing = true;
            }
        }

        var ordered = new List<GroupInfo>();
        foreach (var info in infos)
        {
            Visit(info);
        }

        for (var i = 0; i < ordered.Count; i++)
        {
            var info = ordered[i];
            info.Code = $"G{i + 1:D3}";
            info.DisplayName = names.Assign(info.NormalizedName);
        }

        return ordered;

        void Visit(GroupInfo info)
        {
            if (info.Resolved)
            {
                return;
            }

            if (info.Visiting)
            {
                errors.Add($"Group '{info.RawName}': the parent chain loops.");
                return;
            }

            info.Visiting = true;
            var ok = true;
            var type = default(AccountType);

            if (info.ParentMissing)
            {
                errors.Add($"Group '{info.RawName}': parent group '{info.ParentName}' was not found.");
                ok = false;
            }
            else if (info.Parent is null)
            {
                type = RootType(info.Record);
            }
            else
            {
                Visit(info.Parent);
                if (info.Parent.Resolved && info.Parent.Type is not null)
                {
                    type = info.Parent.Type.Value;
                }
                else
                {
                    ok = false;
                }
            }

            info.Visiting = false;
            info.Resolved = true;
            if (ok)
            {
                info.Type = type;
                ordered.Add(info);
            }
        }
    }

    private static AccountType RootType(TallyGroupRecord record)
    {
        if (string.Equals(NormalizeName(record.RawName), "Capital Account", StringComparison.OrdinalIgnoreCase))
        {
            return AccountType.Equity;
        }

        if (record.IsRevenue && record.IsDeemedPositive)
        {
            return AccountType.Expense;
        }

        if (record.IsRevenue)
        {
            return AccountType.Revenue;
        }

        return record.IsDeemedPositive ? AccountType.Asset : AccountType.Liability;
    }

    private static (HashSet<string> Raw, HashSet<string> Normalized) CollectReferencedLedgerNames(
        TallyVoucherExport transactions)
    {
        var raw = new HashSet<string>(StringComparer.Ordinal);
        var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var voucher in transactions.Vouchers)
        {
            if (!IsImportableType(voucher))
            {
                continue;
            }

            foreach (var line in voucher.LedgerLines)
            {
                var name = line.LedgerName;
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                raw.Add(name);
                normalized.Add(NormalizeName(name));
            }
        }

        return (raw, normalized);
    }

    private static bool HasOpeningBalance(string? text, int decimalPlaces)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return !TryParseAmountMinor(text, decimalPlaces, out var minor) || minor != 0;
    }

    private static bool TryResolveGroup(
        Dictionary<string, GroupInfo> byRawName,
        Dictionary<string, GroupInfo> byNormalizedName,
        string parentName,
        out GroupInfo group)
    {
        if (byRawName.TryGetValue(parentName, out var found))
        {
            group = found;
            return true;
        }

        if (byNormalizedName.TryGetValue(NormalizeName(parentName), out found))
        {
            group = found;
            return true;
        }

        group = null!;
        return false;
    }

    private static bool TryResolveLedger(
        Dictionary<string, TallyPlannedAccount> byRawName,
        Dictionary<string, TallyPlannedAccount> byNormalizedName,
        string ledgerName,
        out TallyPlannedAccount account)
    {
        if (byRawName.TryGetValue(ledgerName, out var found))
        {
            account = found;
            return true;
        }

        var normalized = NormalizeName(ledgerName);
        if (normalized.Length > 0 && byNormalizedName.TryGetValue(normalized, out found))
        {
            account = found;
            return true;
        }

        account = null!;
        return false;
    }

    private static void ValidateOptions(TallyImportOptions options, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(options.BookName))
        {
            errors.Add("The book name is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Currency))
        {
            errors.Add("The currency is required.");
        }

        if (options.DecimalPlaces is < 0 or > 4)
        {
            errors.Add($"Decimal places must be between 0 and 4 (got {options.DecimalPlaces}).");
        }

        if (options.FiscalYearStartMonth is < 1 or > 12)
        {
            errors.Add($"Fiscal year start month must be between 1 and 12 (got {options.FiscalYearStartMonth}).");
        }

        if (options.BooksStartDate < MinimumBooksStartDate)
        {
            errors.Add(
                $"Books start date must be on or after " +
                $"{MinimumBooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} (got " +
                $"{options.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}).");
        }
    }

    private static string NormalizeCurrency(string? code)
    {
        var trimmed = code?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return FallbackCurrency;
        }

        if (string.Equals(trimmed, "₹", StringComparison.Ordinal) ||
            string.Equals(trimmed, "INR", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "RS", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "RS.", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "RE", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "RE.", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "RUPEE", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "RUPEES", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "INDIAN RUPEE", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "INDIAN RUPEES", StringComparison.OrdinalIgnoreCase))
        {
            return FallbackCurrency;
        }

        if (trimmed.Length == 3 && trimmed.All(char.IsAsciiLetter))
        {
            return trimmed.ToUpperInvariant();
        }

        return FallbackCurrency;
    }

    private static DateOnly SuggestBooksStartDate(
        TallyVoucherExport transactions, DateOnly today, int fiscalMonth)
    {
        DateOnly? earliestImported = null;
        DateOnly? earliestAny = null;

        foreach (var voucher in transactions.Vouchers)
        {
            if (!TryParseVoucherDate(voucher.DateText, out var date))
            {
                continue;
            }

            if (earliestAny is null || date < earliestAny.Value)
            {
                earliestAny = date;
            }

            if (IsImportableType(voucher) && (earliestImported is null || date < earliestImported.Value))
            {
                earliestImported = date;
            }
        }

        if (earliestImported is not null)
        {
            return earliestImported.Value;
        }

        if (earliestAny is not null)
        {
            return earliestAny.Value;
        }

        return FiscalYear.Range(today, fiscalMonth).Start;
    }

    private static bool IsImportableType(TallyVoucherRecord voucher)
    {
        if (SkipReasonForFlags(voucher) is not null)
        {
            return false;
        }

        var typeName = NormalizeName(voucher.TypeName);
        return !NonAccountingTypes.Contains(typeName) && TryMapVoucherType(typeName, out _);
    }

    private static string? SkipReasonForFlags(TallyVoucherRecord voucher)
    {
        if (voucher.IsOptional)
        {
            return "Optional";
        }

        if (voucher.IsVoid)
        {
            return "Void";
        }

        if (voucher.IsDeleted)
        {
            return "Deleted";
        }

        if (voucher.IsCancelled)
        {
            return "Cancelled";
        }

        return voucher.IsOpeningBalance ? "Opening balance" : null;
    }

    private static bool TryMapVoucherType(string typeName, out VoucherType type)
    {
        switch (typeName.ToUpperInvariant())
        {
            case "RECEIPT":
                type = VoucherType.Receipt;
                return true;
            case "PAYMENT":
                type = VoucherType.Payment;
                return true;
            case "CONTRA":
                type = VoucherType.Contra;
                return true;
            case "JOURNAL":
                type = VoucherType.Journal;
                return true;
            case "SALES":
                type = VoucherType.Sales;
                return true;
            case "PURCHASE":
                type = VoucherType.Purchase;
                return true;
            case "DEBIT NOTE":
                type = VoucherType.Purchase;
                return true;
            case "CREDIT NOTE":
                type = VoucherType.Sales;
                return true;
            default:
                type = default;
                return false;
        }
    }

    private static bool TryParseVoucherDate(string? text, out DateOnly date)
    {
        date = default;
        var trimmed = text?.Trim();
        return !string.IsNullOrEmpty(trimmed) &&
               DateOnly.TryParseExact(
                   trimmed, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static string? ComposeReference(string? voucherNumber, string? reference)
    {
        var number = voucherNumber?.Trim() ?? string.Empty;
        var trimmedReference = reference?.Trim() ?? string.Empty;
        if (number.Length == 0)
        {
            return trimmedReference.Length == 0 ? null : trimmedReference;
        }

        if (trimmedReference.Length == 0 || string.Equals(trimmedReference, number, StringComparison.Ordinal))
        {
            return number;
        }

        return $"{number} / {trimmedReference}";
    }

    private static string VoucherLabel(string typeName, string? voucherNumber, string? dateLabel)
    {
        var number = voucherNumber?.Trim() ?? string.Empty;
        var identifier = number.Length == 0 ? $"{typeName} (unnumbered)" : $"{typeName} #{number}";
        var date = string.IsNullOrWhiteSpace(dateLabel) ? "unknown date" : dateLabel.Trim();
        return $"{identifier} on {date}";
    }

    /// <summary>
    /// Parses a Tally amount into signed minor units (negative = debit, positive
    /// = credit). Plain numbers are accepted as-is; for display expressions the
    /// base-currency number after the final '=' is used. Currency symbols/codes
    /// around the number are ignored, but a value with more precision than the
    /// book supports is rejected rather than rounded.
    /// </summary>
    private static bool TryParseAmountMinor(string? text, int decimalPlaces, out long minorUnits)
    {
        minorUnits = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var candidate = text.Trim();
        var equalsIndex = candidate.LastIndexOf('=');
        if (equalsIndex >= 0)
        {
            candidate = candidate[(equalsIndex + 1)..].Trim();
            if (candidate.Length == 0)
            {
                return false;
            }
        }

        var index = 0;
        var negative = false;
        var signSeen = false;
        while (index < candidate.Length)
        {
            var ch = candidate[index];
            if (ch is '-' or '+')
            {
                if (signSeen)
                {
                    return false;
                }

                negative = ch == '-';
                signSeen = true;
                index++;
                continue;
            }

            if (char.IsDigit(ch) || ch == '.')
            {
                break;
            }

            index++;
        }

        if (index >= candidate.Length)
        {
            return false;
        }

        var numberStart = index;
        var seenDot = false;
        while (index < candidate.Length)
        {
            var ch = candidate[index];
            if (char.IsDigit(ch) || ch == ',')
            {
                index++;
                continue;
            }

            if (ch == '.')
            {
                if (seenDot)
                {
                    return false;
                }

                seenDot = true;
                index++;
                continue;
            }

            break;
        }

        var numberText = candidate[numberStart..index];
        for (var trailing = index; trailing < candidate.Length; trailing++)
        {
            var ch = candidate[trailing];
            if (char.IsDigit(ch) || ch == '.')
            {
                return false;
            }
        }

        var hasDigit = false;
        foreach (var ch in numberText)
        {
            if (char.IsDigit(ch))
            {
                hasDigit = true;
                break;
            }
        }

        if (!hasDigit)
        {
            return false;
        }

        if (!decimal.TryParse(
                numberText,
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out var major))
        {
            return false;
        }

        if (negative)
        {
            major = -major;
        }

        decimal scaled;
        try
        {
            scaled = major * Pow10(decimalPlaces);
        }
        catch (OverflowException)
        {
            return false;
        }

        if (decimal.Truncate(scaled) != scaled ||
            scaled < long.MinValue ||
            scaled > long.MaxValue)
        {
            return false;
        }

        var value = (long)scaled;
        if (value == long.MinValue)
        {
            return false;
        }

        minorUnits = value;
        return true;
    }

    private static string FormatMinor(long minorMagnitude, int decimalPlaces) =>
        FormatMinor((decimal)minorMagnitude, decimalPlaces);

    private static string FormatMinor(decimal minorMagnitude, int decimalPlaces)
    {
        var major = minorMagnitude / Pow10(decimalPlaces);
        return major.ToString(
            "F" + decimalPlaces.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }

    private static decimal Pow10(int decimalPlaces)
    {
        var factor = 1m;
        for (var i = 0; i < decimalPlaces; i++)
        {
            factor *= 10m;
        }

        return factor;
    }

    /// <summary>
    /// Trims outer whitespace and collapses CR/LF/repeated whitespace to single
    /// spaces, matching the display names Tally's raw names should become.
    /// </summary>
    private static string NormalizeName(string? rawName)
    {
        if (string.IsNullOrEmpty(rawName))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(rawName.Length);
        var pendingSpace = false;
        foreach (var ch in rawName)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (builder.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string? TrimToNull(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static string? ResolveCompanyName(TallyMasterExport masters, TallyVoucherExport transactions)
    {
        return TrimToNull(masters.CompanyName) ?? TrimToNull(transactions.CompanyName);
    }

    private static void Increment(
        Dictionary<(string TallyType, string Reason), int> counts,
        (string TallyType, string Reason) key)
    {
        counts[key] = counts.GetValueOrDefault(key) + 1;
    }

    private static int ReasonRank(string reason)
    {
        var index = Array.IndexOf(SkipReasonOrder, reason);
        return index < 0 ? int.MaxValue : index;
    }

    private sealed class GroupInfo
    {
        public GroupInfo(TallyGroupRecord record, string rawName, string normalizedName)
        {
            Record = record;
            RawName = rawName;
            NormalizedName = normalizedName;
        }

        public TallyGroupRecord Record { get; }

        public string RawName { get; }

        public string NormalizedName { get; }

        public string? ParentName { get; set; }

        public GroupInfo? Parent { get; set; }

        public bool ParentMissing { get; set; }

        public bool Visiting { get; set; }

        public bool Resolved { get; set; }

        public AccountType? Type { get; set; }

        public string? Code { get; set; }

        public string DisplayName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Assigns unique display names: the first use keeps the normalized name,
    /// later collisions get deterministic " (2)", " (3)", ... suffixes.
    /// </summary>
    private sealed class DisplayNameRegistry
    {
        private readonly Dictionary<string, int> _nextSuffix = new(StringComparer.Ordinal);
        private readonly HashSet<string> _used = new(StringComparer.Ordinal);

        public string Assign(string baseName)
        {
            if (_used.Add(baseName))
            {
                return baseName;
            }

            var suffix = _nextSuffix.GetValueOrDefault(baseName, 2);
            while (true)
            {
                var candidate = $"{baseName} ({suffix})";
                suffix++;
                if (_used.Add(candidate))
                {
                    _nextSuffix[baseName] = suffix;
                    return candidate;
                }
            }
        }
    }
}
