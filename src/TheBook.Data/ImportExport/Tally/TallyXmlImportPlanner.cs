using System.Globalization;
using System.Text;
using TheBook.Core;
using static TheBook.Data.ImportExport.Tally.TallyText;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Pure mapping, validation, and option defaults from Tally XML source records
/// to a book import plan. Nothing is written here, so the same source data and
/// options always produce the same plan, errors, and summary.
/// </summary>
public static partial class TallyXmlImportPlanner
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

        var (referencedRawNames, referencedNormalizedNames) = CollectReferencedLedgerNames(transactions);
        var state = new ImportState(
            masters,
            options,
            referencedRawNames,
            referencedNormalizedNames,
            collectVouchers: true);
        foreach (var voucher in transactions.Vouchers)
        {
            state.AddVoucher(voucher);
        }

        return state.BuildPlan(transactions.CompanyName);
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

    private static void ValidateOptions(
        TallyImportOptions options, List<string> errors, bool includeBooksStartDate = true)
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

        if (includeBooksStartDate && options.BooksStartDate < MinimumBooksStartDate)
        {
            AddBooksStartDateError(options.BooksStartDate, errors);
        }
    }

    private static void AddBooksStartDateError(DateOnly date, List<string> errors)
    {
        errors.Add(
            $"Books start date must be on or after " +
            $"{MinimumBooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} (got " +
            $"{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}).");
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

        return SuggestStartDate(earliestImported, earliestAny, today, fiscalMonth);
    }

    private static DateOnly SuggestStartDate(
        DateOnly? earliestImported, DateOnly? earliestAny, DateOnly today, int fiscalMonth)
    {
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
            scaled = major * Money.ScaleFactor(decimalPlaces);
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
        var major = minorMagnitude / Money.ScaleFactor(decimalPlaces);
        return major.ToString(
            "F" + decimalPlaces.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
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
