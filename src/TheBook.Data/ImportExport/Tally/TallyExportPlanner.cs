using System.Globalization;
using System.Text;
using Dapper;
using TheBook.Core;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Pure mapping, validation, and plan building for a Tally XML export.
/// Nothing is written to disk here, so the same book always produces the same
/// plan, mappings, warnings, notes, and errors.
/// </summary>
public static class TallyExportPlanner
{
    private static readonly IReadOnlyDictionary<string, StandardGroup> StandardGroups =
        BuildStandardGroups();

    private static readonly IReadOnlyDictionary<string, AccountType> TransparentRoots =
        new Dictionary<string, AccountType>(StringComparer.OrdinalIgnoreCase)
        {
            ["Assets"] = AccountType.Asset,
            ["Liabilities"] = AccountType.Liability,
            ["Equity"] = AccountType.Equity,
            ["Revenue"] = AccountType.Revenue,
            ["Expenses"] = AccountType.Expense,
        };

    private static readonly IReadOnlyDictionary<AccountType, IReadOnlyList<HintRule>> HintRules =
        BuildHintRules();

    /// <summary>
    /// Builds the complete dry-run export plan. User-facing problems are
    /// returned in <see cref="TallyExportPlan.Errors"/> rather than thrown, so
    /// the preview can show every issue at once.
    /// </summary>
    public static async Task<TallyExportPlan> BuildAsync(
        BookSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var settings = session.Settings;
        var errors = new List<string>();
        var warnings = new List<string>();
        var notes = new List<string>();

        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: cancellationToken);
        var accountsById = accounts.ToDictionary(account => account.Id);
        var infos = new Dictionary<Guid, AccountInfo>();
        foreach (var account in accounts)
        {
            var displayName = (account.Name ?? string.Empty).Trim();
            var nameValid = displayName.Length > 0 && !ContainsControlCharacter(account.Name);
            if (!nameValid)
            {
                errors.Add(displayName.Length == 0
                    ? $"Account {account.Code}: the name must not be blank."
                    : $"Account {account.Code}: the name contains control characters.");
            }

            infos[account.Id] = new AccountInfo(account, displayName, NormalizeName(account.Name), nameValid);
        }

        var customGroupOrder = new List<AccountInfo>();
        var standardMappings = new Dictionary<string, AccountInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var account in accounts)
        {
            if (account.IsGroup)
            {
                ResolveGroup(infos[account.Id]);
            }
        }

        AccountInfo ResolveGroup(AccountInfo info)
        {
            if (info.Resolved)
            {
                return info;
            }

            if (info.Visiting)
            {
                if (!info.CycleReported)
                {
                    errors.Add($"Group '{info.DisplayName}' ({info.Account.Code}): the parent chain loops.");
                    info.CycleReported = true;
                }

                return info;
            }

            info.Visiting = true;
            if (!info.NameValid)
            {
                info.Kind = AccountGroupKind.Invalid;
                info.Resolved = true;
                info.Visiting = false;
                return info;
            }

            var account = info.Account;
            if (StandardGroups.TryGetValue(info.NormalizedKey, out var standard))
            {
                if (standard.Type != account.Type)
                {
                    errors.Add(
                        $"Group '{info.DisplayName}' ({account.Code}) matches Tally standard group " +
                        $"'{standard.Name}' but has account type {account.Type}; the group requires type " +
                        $"{standard.Type}.");
                    info.Kind = AccountGroupKind.Invalid;
                }
                else
                {
                    info.Kind = AccountGroupKind.Standard;
                    info.TallyName = standard.Name;
                    if (standardMappings.TryGetValue(standard.Name, out var first))
                    {
                        errors.Add(
                            $"Duplicate standard group mapping: groups {first.Account.Code} and " +
                            $"{account.Code} both map to Tally standard group '{standard.Name}'.");
                    }
                    else
                    {
                        standardMappings[standard.Name] = info;
                    }
                }

                info.Resolved = true;
                info.Visiting = false;
                return info;
            }

            if (account.ParentId is null &&
                TransparentRoots.TryGetValue(info.NormalizedKey, out var rootType) &&
                rootType == account.Type)
            {
                info.Kind = AccountGroupKind.Transparent;
                info.Resolved = true;
                info.Visiting = false;
                return info;
            }

            string? parentName = null;
            if (account.ParentId is Guid parentId)
            {
                if (!accountsById.TryGetValue(parentId, out var parentAccount))
                {
                    errors.Add(
                        $"Group '{info.DisplayName}' ({account.Code}): parent account " +
                        $"{parentId.ToString("N", CultureInfo.InvariantCulture)} was not found.");
                }
                else if (!parentAccount.IsGroup)
                {
                    errors.Add(
                        $"Group '{info.DisplayName}' ({account.Code}): parent account " +
                        $"'{SafeAccountName(parentAccount)}' ({parentAccount.Code}) is not a group.");
                }
                else
                {
                    var parentInfo = ResolveGroup(infos[parentAccount.Id]);
                    if (!parentInfo.Visiting &&
                        parentInfo.Kind is AccountGroupKind.Standard or AccountGroupKind.Custom)
                    {
                        parentName = parentInfo.TallyName;
                    }
                }
            }

            parentName ??= ResolveDefaultGroup(account.Type, info.NormalizedKey);
            info.Kind = AccountGroupKind.Custom;
            info.TallyName = info.DisplayName;
            info.CustomParentName = parentName;
            info.Resolved = true;
            info.Visiting = false;
            customGroupOrder.Add(info);
            return info;
        }

        var ledgerInfos = accounts
            .Where(account => !account.IsGroup)
            .Select(account => infos[account.Id])
            .ToList();

        var ledgerByKey = new Dictionary<string, AccountInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var ledger in ledgerInfos)
        {
            if (!ledger.NameValid)
            {
                continue;
            }

            if (ledgerByKey.TryGetValue(ledger.NormalizedKey, out var first))
            {
                errors.Add(
                    $"Duplicate ledger name '{ledger.DisplayName}' (accounts {first.Account.Code} and " +
                    $"{ledger.Account.Code}).");
            }
            else
            {
                ledgerByKey[ledger.NormalizedKey] = ledger;
            }

            if (StandardGroups.TryGetValue(ledger.NormalizedKey, out var standard))
            {
                errors.Add(
                    $"Ledger '{ledger.DisplayName}' ({ledger.Account.Code}) collides with Tally standard " +
                    $"group '{standard.Name}'.");
            }
        }

        var customByKey = new Dictionary<string, AccountInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var custom in customGroupOrder)
        {
            if (customByKey.TryGetValue(custom.NormalizedKey, out var first))
            {
                errors.Add(
                    $"Duplicate custom group name '{custom.DisplayName}' (accounts {first.Account.Code} and " +
                    $"{custom.Account.Code}).");
            }
            else
            {
                customByKey[custom.NormalizedKey] = custom;
            }

            if (ledgerByKey.TryGetValue(custom.NormalizedKey, out var ledger))
            {
                errors.Add(
                    $"Custom group '{custom.DisplayName}' ({custom.Account.Code}) collides with ledger " +
                    $"'{ledger.DisplayName}' ({ledger.Account.Code}).");
            }
        }

        foreach (var ledger in ledgerInfos)
        {
            if (ledger.NameValid)
            {
                ledger.LedgerParent = ResolveLedgerParent(ledger);
            }
        }

        string ResolveLedgerParent(AccountInfo ledger)
        {
            string? parentName = null;
            var account = ledger.Account;
            if (account.ParentId is Guid parentId)
            {
                if (!accountsById.TryGetValue(parentId, out var parentAccount))
                {
                    errors.Add(
                        $"Ledger '{ledger.DisplayName}' ({account.Code}): parent account " +
                        $"{parentId.ToString("N", CultureInfo.InvariantCulture)} was not found.");
                }
                else if (!parentAccount.IsGroup)
                {
                    errors.Add(
                        $"Ledger '{ledger.DisplayName}' ({account.Code}): parent account " +
                        $"'{SafeAccountName(parentAccount)}' ({parentAccount.Code}) is not a group.");
                }
                else
                {
                    var parentInfo = ResolveGroup(infos[parentAccount.Id]);
                    if (!parentInfo.Visiting &&
                        parentInfo.Kind is AccountGroupKind.Standard or AccountGroupKind.Custom)
                    {
                        parentName = parentInfo.TallyName;
                    }
                }
            }

            return parentName ?? ResolveDefaultGroup(account.Type, ledger.NormalizedKey);
        }

        var voucherRows = await session.Connection.QueryAsync<VoucherRow>(
            new CommandDefinition(
                """
                SELECT id, type, number, date, narration, reference, is_reversal
                FROM vouchers
                ORDER BY date, number;
                """,
                cancellationToken: cancellationToken));
        var lineRows = await session.Connection.QueryAsync<VoucherLineRow>(
            new CommandDefinition(
                """
                SELECT voucher_id, account_id, amount_minor, sort_order
                FROM voucher_lines
                ORDER BY voucher_id, sort_order, rowid;
                """,
                cancellationToken: cancellationToken));

        var linesByVoucher = new Dictionary<string, List<VoucherLineRow>>(StringComparer.Ordinal);
        foreach (var line in lineRows)
        {
            if (!linesByVoucher.TryGetValue(line.voucher_id, out var lines))
            {
                lines = [];
                linesByVoucher[line.voucher_id] = lines;
            }

            lines.Add(line);
        }

        var parsedVouchers = new List<ParsedVoucher>();
        foreach (var row in voucherRows)
        {
            if (!Enum.TryParse<VoucherType>(row.type, ignoreCase: false, out var type) ||
                !Enum.IsDefined(type))
            {
                errors.Add($"Voucher '{row.number}' ({row.id}): unknown voucher type '{row.type}'.");
                continue;
            }

            if (!DateOnly.TryParseExact(
                    row.date,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var date))
            {
                errors.Add($"Voucher '{row.number}' ({row.id}): invalid date '{row.date}'.");
                continue;
            }

            var label = ContainsControlCharacter(row.number)
                ? $"Voucher ({row.id})"
                : $"Voucher '{row.number}' ({row.id})";
            var fieldsValid = true;
            if (ContainsControlCharacter(row.number))
            {
                errors.Add($"{label}: the voucher number contains control characters.");
                fieldsValid = false;
            }

            if (ContainsControlCharacter(row.narration))
            {
                errors.Add($"{label}: the narration contains control characters.");
                fieldsValid = false;
            }

            if (ContainsControlCharacter(row.reference))
            {
                errors.Add($"{label}: the reference contains control characters.");
                fieldsValid = false;
            }

            if (!fieldsValid)
            {
                continue;
            }

            linesByVoucher.TryGetValue(row.id, out var lines);
            parsedVouchers.Add(new ParsedVoucher(
                type,
                row.number,
                date,
                row.narration,
                row.reference,
                row.is_reversal != 0,
                lines ?? []));
        }

        var orderedVouchers = parsedVouchers
            .OrderBy(voucher => voucher.Date)
            .ThenBy(voucher => voucher.Number, StringComparer.Ordinal)
            .ToList();

        decimal openingTotal = 0m;
        var openingByAccount = new Dictionary<Guid, decimal>();
        foreach (var voucher in orderedVouchers)
        {
            if (voucher.Date >= settings.BooksStartDate)
            {
                continue;
            }

            foreach (var line in voucher.Lines)
            {
                if (!TryParseGuid(line.account_id, out var accountId))
                {
                    errors.Add($"Opening balance line for voucher '{voucher.Number}' has an invalid account id.");
                    continue;
                }

                if (!infos.TryGetValue(accountId, out var accountInfo))
                {
                    errors.Add(
                        $"Opening balance line for voucher '{voucher.Number}' references unknown account " +
                        $"{accountId.ToString("N", CultureInfo.InvariantCulture)}.");
                    continue;
                }

                if (accountInfo.Account.IsGroup)
                {
                    errors.Add(
                        $"Opening balance line for voucher '{voucher.Number}' references group account " +
                        $"'{SafeAccountName(accountInfo.Account)}' ({accountInfo.Account.Code}) which is not a ledger.");
                    continue;
                }

                if (!accountInfo.NameValid)
                {
                    continue;
                }

                openingByAccount[accountId] =
                    openingByAccount.GetValueOrDefault(accountId) + line.amount_minor;
                openingTotal += line.amount_minor;
            }
        }

        var openingAmounts = new Dictionary<Guid, long>();
        decimal openingDebit = 0m;
        decimal openingCredit = 0m;
        var openingLedgerCount = 0;
        foreach (var (accountId, amount) in openingByAccount)
        {
            if (amount == 0m)
            {
                openingAmounts[accountId] = 0;
                continue;
            }

            if (amount < long.MinValue || amount > long.MaxValue)
            {
                var info = infos[accountId];
                errors.Add(
                    $"Ledger '{info.DisplayName}' ({info.Account.Code}): opening balance is too large to export.");
                openingAmounts[accountId] = 0;
                continue;
            }

            var minor = (long)amount;
            openingAmounts[accountId] = minor;
            openingLedgerCount++;
            if (minor < 0)
            {
                openingDebit += -(decimal)minor;
            }
            else
            {
                openingCredit += minor;
            }
        }

        if (openingTotal != 0m)
        {
            errors.Add(
                $"Opening balances do not balance (off by " +
                $"{FormatMinorDecimal(Math.Abs(openingTotal), settings)}).");
        }

        var openingDebitMinor = ToSummaryAmount(
            openingDebit, "Opening debit total is too large to export.", errors);
        var openingCreditMinor = ToSummaryAmount(
            openingCredit, "Opening credit total is too large to export.", errors);

        var vouchers = new List<TallyExportVoucher>();
        var voucherCounts = new Dictionary<VoucherType, int>();
        foreach (var voucher in orderedVouchers)
        {
            if (voucher.Date < settings.BooksStartDate)
            {
                continue;
            }

            var label = VoucherLabel(voucher);
            var exportType = voucher.Type;
            if (voucher.Type == VoucherType.Opening)
            {
                if (!voucher.IsReversal)
                {
                    errors.Add($"{label}: an Opening voucher cannot be exported in Transactions.xml.");
                    continue;
                }

                // A reversed Opening voucher is dated on or after BooksStartDate and
                // already carries negated lines; export it as a Journal so Tally's
                // balances match The Book's Trial Balance.
                exportType = VoucherType.Journal;
            }

            var aggregated = new List<AggregatedLine>();
            var indexByAccount = new Dictionary<Guid, int>();
            var hasLineError = false;
            foreach (var line in voucher.Lines)
            {
                if (!TryParseGuid(line.account_id, out var accountId))
                {
                    errors.Add($"{label}: a line has an invalid account id.");
                    hasLineError = true;
                    continue;
                }

                if (!infos.TryGetValue(accountId, out var accountInfo))
                {
                    errors.Add(
                        $"{label}: a line references unknown account " +
                        $"{accountId.ToString("N", CultureInfo.InvariantCulture)}.");
                    hasLineError = true;
                    continue;
                }

                if (accountInfo.Account.IsGroup)
                {
                    errors.Add(
                        $"{label}: a line references group account '{SafeAccountName(accountInfo.Account)}' " +
                        $"({accountInfo.Account.Code}) which is not a ledger.");
                    hasLineError = true;
                    continue;
                }

                if (!accountInfo.NameValid)
                {
                    errors.Add(
                        $"{label}: a line references ledger account {accountInfo.Account.Code} whose name is invalid.");
                    hasLineError = true;
                    continue;
                }

                if (indexByAccount.TryGetValue(accountId, out var index))
                {
                    var existing = aggregated[index];
                    aggregated[index] = existing with { Amount = existing.Amount + line.amount_minor };
                }
                else
                {
                    indexByAccount[accountId] = aggregated.Count;
                    aggregated.Add(new AggregatedLine(accountInfo, line.amount_minor));
                }
            }

            if (hasLineError)
            {
                continue;
            }

            var nonZero = aggregated.Where(line => line.Amount != 0m).ToList();
            if (nonZero.Count < 2)
            {
                errors.Add(
                    $"{label}: a voucher needs at least two non-zero ledger lines after aggregation.");
                continue;
            }

            var lineSum = nonZero.Sum(line => line.Amount);
            if (lineSum != 0m)
            {
                errors.Add(
                    $"{label}: voucher lines do not balance (off by " +
                    $"{FormatMinorDecimal(Math.Abs(lineSum), settings)}).");
                continue;
            }

            var exportLines = new List<TallyExportLine>(nonZero.Count);
            var amountError = false;
            foreach (var line in nonZero)
            {
                if (line.Amount < long.MinValue || line.Amount > long.MaxValue)
                {
                    errors.Add(
                        $"{label}: the amount for ledger '{line.Info.DisplayName}' is too large to export.");
                    amountError = true;
                    break;
                }

                exportLines.Add(new TallyExportLine(line.Info.DisplayName, (long)line.Amount));
            }

            if (amountError)
            {
                continue;
            }

            vouchers.Add(new TallyExportVoucher(
                exportType,
                voucher.Number,
                voucher.Date,
                TrimToNull(voucher.Narration),
                TrimToNull(voucher.Reference),
                exportLines));
            voucherCounts[exportType] = voucherCounts.GetValueOrDefault(exportType) + 1;
        }

        var customGroups = customGroupOrder
            .Select(info => new TallyExportGroup(info.TallyName!, info.CustomParentName!))
            .ToList();

        var ledgers = new List<TallyExportLedger>();
        var mappings = new List<TallyAccountMapping>();
        foreach (var account in accounts)
        {
            var info = infos[account.Id];
            if (account.IsGroup)
            {
                if (info.Kind == AccountGroupKind.Standard)
                {
                    mappings.Add(new TallyAccountMapping(
                        account.Code,
                        info.DisplayName,
                        true,
                        TallyMappingKind.StandardGroup,
                        info.TallyName!,
                        null));
                }
                else if (info.Kind == AccountGroupKind.Custom)
                {
                    mappings.Add(new TallyAccountMapping(
                        account.Code,
                        info.DisplayName,
                        true,
                        TallyMappingKind.CustomGroup,
                        info.TallyName!,
                        info.CustomParentName));
                }
            }
            else if (info.NameValid)
            {
                var parentName = info.LedgerParent!;
                var openingMinor = openingAmounts.GetValueOrDefault(account.Id);
                ledgers.Add(new TallyExportLedger(
                    account.Code,
                    info.DisplayName,
                    parentName,
                    openingMinor));
                mappings.Add(new TallyAccountMapping(
                    account.Code,
                    info.DisplayName,
                    false,
                    TallyMappingKind.Ledger,
                    info.DisplayName,
                    parentName));
            }
        }

        var standardNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mapping in mappings)
        {
            if (mapping.Kind == TallyMappingKind.StandardGroup)
            {
                standardNames.Add(mapping.TallyName);
            }
            else if (mapping.TallyParent is not null &&
                     StandardGroups.TryGetValue(NormalizeName(mapping.TallyParent), out var parentStandard))
            {
                standardNames.Add(parentStandard.Name);
            }
        }

        if (!string.Equals(settings.Currency, "INR", StringComparison.OrdinalIgnoreCase) ||
            settings.DecimalPlaces != 2)
        {
            warnings.Add(
                $"The Book currency is '{settings.Currency}' with {settings.DecimalPlaces} decimal " +
                "places. Create the Tally company with matching base currency and decimal places; " +
                "otherwise Tally may store or display amounts differently.");
        }

        var booksStart = settings.BooksStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        notes.Add(
            $"Import into a fresh Tally company whose books start on {booksStart}; existing Tally " +
            "companies and data are left untouched.");

        var fiscalYearCount = vouchers
            .Select(voucher => FiscalYear.Label(voucher.Date, settings.FiscalYearStartMonth))
            .Distinct()
            .Count();
        if (fiscalYearCount > 1)
        {
            notes.Add(
                $"Vouchers span multiple fiscal years. Create the Tally company with books starting on " +
                $"{booksStart} and use Tally's Change Period to view older years.");
        }

        var inactiveCount = accounts.Count(account => !account.IsActive);
        if (inactiveCount > 0)
        {
            notes.Add(
                $"Inactive accounts are still exported ({inactiveCount} inactive " +
                $"{(inactiveCount == 1 ? "account" : "accounts")}).");
        }

        notes.Add(
            "Only ledger accounts, opening balances and accounting voucher lines are exported; " +
            "inventory items, GST/e-way-bill/e-invoice details, payroll, bill-wise references, cost " +
            "centres, bank reconciliation metadata and foreign-currency detail are not present.");

        var voucherCountList = voucherCounts
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new TallyVoucherCount(pair.Key, pair.Value))
            .ToList();

        var summary = new TallyExportSummary(
            customGroups.Count,
            standardNames.Count,
            ledgers.Count,
            openingLedgerCount,
            openingDebitMinor,
            openingCreditMinor,
            voucherCountList);

        return new TallyExportPlan(
            settings.Name,
            settings.Currency,
            settings.DecimalPlaces,
            settings.BooksStartDate,
            settings.FiscalYearStartMonth,
            mappings,
            customGroups,
            ledgers,
            vouchers,
            summary,
            warnings,
            notes,
            errors);
    }

    private static IReadOnlyDictionary<string, StandardGroup> BuildStandardGroups()
    {
        (string Name, AccountType Type)[] definitions =
        [
            ("Current Assets", AccountType.Asset),
            ("Fixed Assets", AccountType.Asset),
            ("Investments", AccountType.Asset),
            ("Misc. Expenses (ASSET)", AccountType.Asset),
            ("Bank Accounts", AccountType.Asset),
            ("Cash-in-Hand", AccountType.Asset),
            ("Deposits (Asset)", AccountType.Asset),
            ("Loans & Advances (Asset)", AccountType.Asset),
            ("Stock-in-Hand", AccountType.Asset),
            ("Sundry Debtors", AccountType.Asset),
            ("Current Liabilities", AccountType.Liability),
            ("Loans (Liability)", AccountType.Liability),
            ("Branch / Divisions", AccountType.Liability),
            ("Suspense A/c", AccountType.Liability),
            ("Bank OD A/c", AccountType.Liability),
            ("Duties & Taxes", AccountType.Liability),
            ("Provisions", AccountType.Liability),
            ("Secured Loans", AccountType.Liability),
            ("Sundry Creditors", AccountType.Liability),
            ("Unsecured Loans", AccountType.Liability),
            ("Capital Account", AccountType.Equity),
            ("Reserves & Surplus", AccountType.Equity),
            ("Sales Accounts", AccountType.Revenue),
            ("Direct Incomes", AccountType.Revenue),
            ("Indirect Incomes", AccountType.Revenue),
            ("Purchase Accounts", AccountType.Expense),
            ("Direct Expenses", AccountType.Expense),
            ("Indirect Expenses", AccountType.Expense),
        ];

        var lookup = new Dictionary<string, StandardGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, type) in definitions)
        {
            lookup.Add(NormalizeName(name), new StandardGroup(name, type));
        }

        return lookup;
    }

    private static IReadOnlyDictionary<AccountType, IReadOnlyList<HintRule>> BuildHintRules() =>
        new Dictionary<AccountType, IReadOnlyList<HintRule>>
        {
            [AccountType.Asset] =
            [
                Hint("Deposits (Asset)", "fixed deposit", "term deposit", "deposit"),
                Hint("Cash-in-Hand", "cash"),
                Hint("Bank Accounts", "bank"),
                Hint("Sundry Debtors", "receivable", "debtor"),
                Hint("Stock-in-Hand", "stock", "inventory"),
                Hint("Loans & Advances (Asset)", "advance", "loan"),
                Hint("Investments", "investment"),
                Hint(
                    "Fixed Assets",
                    "fixed asset",
                    "furniture",
                    "building",
                    "vehicle",
                    "equipment",
                    "computer",
                    "machinery",
                    "plant"),
            ],
            [AccountType.Liability] =
            [
                Hint("Bank OD A/c", "bank od"),
                Hint("Secured Loans", "secured loan"),
                Hint("Unsecured Loans", "unsecured loan"),
                Hint("Duties & Taxes", "duty", "duties", "tax", "taxes", "gst"),
                Hint("Sundry Creditors", "creditor", "payable"),
                Hint("Provisions", "provision"),
                Hint("Loans (Liability)", "loan"),
            ],
            [AccountType.Equity] =
            [
                Hint("Reserves & Surplus", "reserve", "surplus"),
            ],
            [AccountType.Revenue] =
            [
                Hint("Sales Accounts", "sales"),
                Hint("Direct Incomes", "direct"),
            ],
            [AccountType.Expense] =
            [
                Hint("Purchase Accounts", "purchase"),
                Hint("Direct Expenses", "direct"),
            ],
        };

    private static HintRule Hint(string target, params string[] keywords) =>
        new(keywords.Select(keyword => (IReadOnlyList<string>)Tokenize(keyword)).ToList(), target);

    private static string ResolveDefaultGroup(AccountType type, string normalizedName)
    {
        if (HintRules.TryGetValue(type, out var rules))
        {
            var tokens = Tokenize(normalizedName);
            foreach (var rule in rules)
            {
                foreach (var keywordTokens in rule.KeywordTokens)
                {
                    if (MatchesPhrase(tokens, keywordTokens))
                    {
                        return rule.Target;
                    }
                }
            }
        }

        return type switch
        {
            AccountType.Asset => "Current Assets",
            AccountType.Liability => "Current Liabilities",
            AccountType.Equity => "Capital Account",
            AccountType.Revenue => "Indirect Incomes",
            AccountType.Expense => "Indirect Expenses",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown account type."),
        };
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
            }
            else if (builder.Length > 0)
            {
                tokens.Add(builder.ToString());
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            tokens.Add(builder.ToString());
        }

        return tokens;
    }

    private static bool MatchesPhrase(List<string> tokens, IReadOnlyList<string> keywordTokens)
    {
        if (keywordTokens.Count == 0 || tokens.Count < keywordTokens.Count)
        {
            return false;
        }

        for (var start = 0; start <= tokens.Count - keywordTokens.Count; start++)
        {
            var matched = true;
            for (var i = 0; i < keywordTokens.Count; i++)
            {
                var token = tokens[start + i];
                var keyword = keywordTokens[i];
                if (!string.Equals(token, keyword, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(token, keyword + "s", StringComparison.OrdinalIgnoreCase))
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                return true;
            }
        }

        return false;
    }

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

    private static bool ContainsControlCharacter(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (char.IsControl(ch))
            {
                return true;
            }
        }

        return false;
    }

    private static string SafeAccountName(Account account)
    {
        var trimmed = (account.Name ?? string.Empty).Trim();
        return trimmed.Length == 0 || ContainsControlCharacter(trimmed) ? account.Code : trimmed;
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

    private static bool TryParseGuid(string? text, out Guid id) =>
        Guid.TryParseExact(text, "N", out id);

    private static string VoucherLabel(ParsedVoucher voucher) =>
        $"{voucher.Type} #{voucher.Number} on " +
        $"{voucher.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    private static string FormatMinorDecimal(decimal minorUnits, BookSettings settings)
    {
        if (minorUnits >= long.MinValue && minorUnits <= long.MaxValue)
        {
            return new Money((long)minorUnits, settings.DecimalPlaces, settings.Currency)
                .Format(CultureInfo.InvariantCulture);
        }

        var factor = 1m;
        for (var i = 0; i < settings.DecimalPlaces; i++)
        {
            factor *= 10m;
        }

        return (minorUnits / factor).ToString(
            "F" + settings.DecimalPlaces.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }

    private static long ToSummaryAmount(decimal value, string errorMessage, List<string> errors)
    {
        if (value < long.MinValue || value > long.MaxValue)
        {
            errors.Add(errorMessage);
            return 0;
        }

        return (long)value;
    }

    private sealed record StandardGroup(string Name, AccountType Type);

    private sealed record HintRule(IReadOnlyList<IReadOnlyList<string>> KeywordTokens, string Target);

    private enum AccountGroupKind
    {
        Unresolved,
        Transparent,
        Standard,
        Custom,
        Invalid,
    }

    private sealed class AccountInfo
    {
        public AccountInfo(Account account, string displayName, string normalizedKey, bool nameValid)
        {
            Account = account;
            DisplayName = displayName;
            NormalizedKey = normalizedKey;
            NameValid = nameValid;
        }

        public Account Account { get; }

        public string DisplayName { get; }

        public string NormalizedKey { get; }

        public bool NameValid { get; }

        public AccountGroupKind Kind { get; set; }

        public string? TallyName { get; set; }

        public string? CustomParentName { get; set; }

        public string? LedgerParent { get; set; }

        public bool Resolved { get; set; }

        public bool Visiting { get; set; }

        public bool CycleReported { get; set; }
    }

    private sealed record AggregatedLine(AccountInfo Info, decimal Amount);

    private sealed record VoucherRow(
        string id,
        string type,
        string number,
        string date,
        string? narration,
        string? reference,
        long is_reversal);

    private sealed record VoucherLineRow(
        string voucher_id,
        string account_id,
        long amount_minor,
        long sort_order);

    private sealed record ParsedVoucher(
        VoucherType Type,
        string Number,
        DateOnly Date,
        string? Narration,
        string? Reference,
        bool IsReversal,
        IReadOnlyList<VoucherLineRow> Lines);
}
