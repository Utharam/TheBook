using System.Globalization;
using System.Text.Json;
using TheBook.Core;
using TheBook.Data;
using TheBook.Reports;

namespace TheBook.Agent;

/// <summary>
/// Executes the read-only agent tools against a book file. Each book tool opens
/// the book with <see cref="BookSession.OpenReadOnlyAsync"/> for that call and
/// disposes it immediately, so it never touches the app's <c>.ledger.lock</c>,
/// always sees the latest committed data, and releases SQLite promptly. Calls
/// on one host are serialized so a host can be shared safely between threads.
/// </summary>
public sealed class BookToolHost : IAsyncDisposable, IDisposable
{
    public const string NoBookMessage =
        "No book selected. Start the MCP server with --book <path> or set THEBOOK_BOOK to a .ledger file.";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<DateOnly> _today;
    private readonly string? _bookUsername;
    private readonly string? _bookPassword;
    private int _disposed;

    /// <param name="bookPath">Path to the <c>.ledger</c> file, or null for no book.</param>
    /// <param name="settingsPath">
    /// Optional override for the user's <c>settings.json</c> used by
    /// <c>list_recent_books</c>; defaults to <see cref="DefaultSettingsPath"/>.
    /// </param>
    /// <param name="todayProvider">Clock override for tests; defaults to today's date.</param>
    public BookToolHost(
        string? bookPath,
        string? settingsPath = null,
        Func<DateOnly>? todayProvider = null,
        string? bookUsername = null,
        string? bookPassword = null)
    {
        BookPath = string.IsNullOrWhiteSpace(bookPath) ? null : Path.GetFullPath(bookPath);
        SettingsPath = string.IsNullOrWhiteSpace(settingsPath)
            ? DefaultSettingsPath
            : Path.GetFullPath(settingsPath);
        _today = todayProvider ?? (() => DateOnly.FromDateTime(DateTime.Today));
        _bookUsername = string.IsNullOrWhiteSpace(bookUsername) ? null : bookUsername.Trim();
        _bookPassword = string.IsNullOrEmpty(bookPassword) ? null : bookPassword;
    }

    /// <summary>Full path of the configured book, or null when none was selected.</summary>
    public string? BookPath { get; }

    /// <summary>Full path of the settings.json used for the recent-books list.</summary>
    public string SettingsPath { get; }

    /// <summary><c>%LOCALAPPDATA%\TheBook\settings.json</c>.</summary>
    public static string DefaultSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TheBook",
        "settings.json");

    /// <summary>The v1 read-only tool catalog.</summary>
    public IReadOnlyList<ToolDefinition> Tools => ToolCatalog.Tools;

    /// <summary>
    /// Executes a tool by name. Unknown arguments, bad types, missing books, and
    /// book/schema failures come back as <see cref="ToolResult.IsError"/> results
    /// whose text is still JSON.
    /// </summary>
    public async Task<ToolResult> ExecuteAsync(
        string toolName,
        JsonElement? arguments = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (string.IsNullOrWhiteSpace(toolName))
        {
            return ToolResult.Error(
                $"Tool name is required. Available tools: {AvailableToolNames()}.");
        }

        if (!ToolCatalog.TryGet(toolName, out var definition))
        {
            return ToolResult.Error(
                $"Unknown tool '{toolName}'. Available tools: {AvailableToolNames()}.");
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            ToolArgs args;
            try
            {
                args = ToolArgs.Create(arguments, definition);
            }
            catch (ToolInputException ex)
            {
                return ToolResult.Error(ex.Message);
            }

            try
            {
                return await ExecuteCoreAsync(definition, args, cancellationToken);
            }
            catch (ToolInputException ex)
            {
                return ToolResult.Error(ex.Message);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var message = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                return ToolResult.Error(message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _disposed, 1);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<ToolResult> ExecuteCoreAsync(
        ToolDefinition definition,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        if (definition.Name == ToolCatalog.ListRecentBooks)
        {
            return await ListRecentBooksAsync(cancellationToken);
        }

        if (BookPath is null)
        {
            return ToolResult.Error(NoBookMessage);
        }

        await using var session = BookSecurityStore.IsProtected(BookPath) && _bookPassword is not null
            ? await BookSession.OpenReadOnlyAsync(
                BookPath,
                _bookUsername ?? BookSecurityStore.DefaultAdminUsername,
                _bookPassword,
                cancellationToken)
            : await BookSession.OpenReadOnlyAsync(BookPath, cancellationToken);
        return definition.Name switch
        {
            ToolCatalog.BookSummary => await BookSummaryAsync(session, cancellationToken),
            ToolCatalog.ListAccounts => await ListAccountsAsync(session, args, cancellationToken),
            ToolCatalog.SearchVouchers => await SearchVouchersAsync(session, args, cancellationToken),
            ToolCatalog.Daybook => await DaybookAsync(session, args, cancellationToken),
            ToolCatalog.TrialBalance => await TrialBalanceAsync(session, args, cancellationToken),
            ToolCatalog.ProfitAndLoss => await ProfitAndLossAsync(session, args, cancellationToken),
            ToolCatalog.BalanceSheet => await BalanceSheetAsync(session, args, cancellationToken),
            ToolCatalog.LedgerStatement => await LedgerStatementAsync(session, args, cancellationToken),
            _ => ToolResult.Error($"Unknown tool '{definition.Name}'."),
        };
    }

    private async Task<ToolResult> ListRecentBooksAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<RecentBook> stored;
        try
        {
            stored = (await new AppSettingsStore(SettingsPath).LoadAsync(cancellationToken)).RecentBooks;
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException or JsonException)
        {
            stored = [];
        }

        var books = stored
            .Where(book => book is not null && !string.IsNullOrWhiteSpace(book.Path))
            .OrderByDescending(book => book.LastOpened)
            .Select(book => new
            {
                path = book.Path,
                name = string.IsNullOrWhiteSpace(book.Name)
                    ? Path.GetFileName(book.Path)
                    : book.Name,
                lastOpened = book.LastOpened
                    .ToUniversalTime()
                    .ToString("O", CultureInfo.InvariantCulture),
                exists = File.Exists(book.Path),
            })
            .ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            settingsPath = SettingsPath,
            count = books.Count,
            books,
        }));
    }

    private async Task<ToolResult> BookSummaryAsync(
        BookSession session,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var today = _today();
        var fiscalYear = FiscalYear.Range(today, settings.FiscalYearStartMonth);
        var balanceSheet = await new BalanceSheetService().BuildAsync(session, today, cancellationToken);
        var profitAndLoss = await new ProfitAndLossService().BuildAsync(
            session,
            fiscalYear.Start,
            today,
            cancellationToken);
        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: cancellationToken);
        var legalName = await new BookRepository(session).GetLegalNameAsync(cancellationToken);
        var voucherCount = await CountVouchersAsync(session, cancellationToken);

        return ToolResult.Success(AgentJson.Serialize(new
        {
            name = settings.Name,
            legalName,
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            fiscalYearStartMonth = settings.FiscalYearStartMonth,
            booksStartDate = Iso(settings.BooksStartDate),
            asOf = Iso(today),
            fiscalYear = new
            {
                start = Iso(fiscalYear.Start),
                end = Iso(fiscalYear.End),
            },
            counts = new
            {
                accounts = accounts.Count,
                vouchers = voucherCount,
            },
            totals = new
            {
                assetsMinor = balanceSheet.Totals.AssetsMinor,
                liabilitiesMinor = balanceSheet.Totals.LiabilitiesMinor,
                equityMinor = balanceSheet.Totals.EquityMinor,
                revenueMinor = profitAndLoss.Totals.RevenueMinor,
                expensesMinor = profitAndLoss.Totals.ExpensesMinor,
                netProfitMinor = profitAndLoss.Totals.NetProfitMinor,
                balanceSheetBalanced = balanceSheet.Totals.IsBalanced,
            },
        }));
    }

    private static async Task<ToolResult> ListAccountsAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var type = args.OptionalEnum<AccountType>("type");
        var includeInactive = args.OptionalBool("includeInactive", false);
        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: cancellationToken);

        var rows = accounts
            .Where(account => (includeInactive || account.IsActive) &&
                              (type is null || account.Type == type))
            .Select(account => new
            {
                id = account.Id.ToString("D"),
                parentId = account.ParentId?.ToString("D"),
                code = account.Code,
                name = account.Name,
                type = account.Type.ToString(),
                isGroup = account.IsGroup,
                isActive = account.IsActive,
                description = account.Description,
            })
            .ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            count = rows.Count,
            accounts = rows,
        }));
    }

    private async Task<ToolResult> SearchVouchersAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var (from, to) = ResolveRange(args, settings);
        var type = args.OptionalEnum<VoucherType>("type");
        var text = args.OptionalString("text");
        var limit = args.OptionalInt("limit", 50, 1, 500);
        var accountRef = args.OptionalString("account");

        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: cancellationToken);
        var accountMap = accounts.ToDictionary(account => account.Id);
        Account? accountFilter = null;
        if (accountRef is not null)
        {
            accountFilter = FindAccount(accounts, null, accountRef);
        }

        var entries = await new DaybookService().GetAsync(
            session,
            from,
            to,
            type,
            search: null,
            cancellationToken);

        IEnumerable<DaybookEntry> query = entries;
        if (accountFilter is not null)
        {
            var filterId = accountFilter.Id;
            query = query.Where(entry => entry.Lines.Any(line => line.AccountId == filterId));
        }

        if (text is not null)
        {
            query = query.Where(entry => MatchesVoucher(entry, text, accountMap));
        }

        var matched = query.ToList();
        var vouchers = matched
            .Take(limit)
            .Select(entry => ToVoucherJson(entry, accountMap))
            .ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            from = Iso(from),
            to = Iso(to),
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            type = type?.ToString(),
            account = accountFilter is null
                ? null
                : new
                {
                    id = accountFilter.Id.ToString("D"),
                    code = accountFilter.Code,
                    name = accountFilter.Name,
                },
            text,
            count = vouchers.Count,
            totalMatches = matched.Count,
            vouchers,
        }));
    }

    private async Task<ToolResult> DaybookAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var (from, to) = ResolveRange(args, settings);
        var type = args.OptionalEnum<VoucherType>("type");

        var entries = await new DaybookService().GetAsync(
            session,
            from,
            to,
            type,
            search: null,
            cancellationToken);
        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: cancellationToken);
        var accountMap = accounts.ToDictionary(account => account.Id);
        var vouchers = entries.Select(entry => ToVoucherJson(entry, accountMap)).ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            from = Iso(from),
            to = Iso(to),
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            type = type?.ToString(),
            count = vouchers.Count,
            vouchers,
        }));
    }

    private async Task<ToolResult> TrialBalanceAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var (from, to) = ResolveRange(args, settings);
        var report = await new TrialBalanceService().BuildAsync(session, from, to, cancellationToken);
        var rows = report.Rows.Select(row => new
        {
            accountId = row.AccountId.ToString("D"),
            parentId = row.ParentId?.ToString("D"),
            code = row.Code,
            name = row.Name,
            type = row.Type.ToString(),
            isGroup = row.IsGroup,
            level = row.Level,
            openingMinor = row.OpeningMinor,
            debitMinor = row.DebitMinor,
            creditMinor = row.CreditMinor,
            closingMinor = row.ClosingMinor,
        }).ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            from = Iso(from),
            to = Iso(to),
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            rows,
            totals = new
            {
                openingDebitMinor = report.Totals.OpeningDebitMinor,
                openingCreditMinor = report.Totals.OpeningCreditMinor,
                debitMinor = report.Totals.DebitMinor,
                creditMinor = report.Totals.CreditMinor,
                closingDebitMinor = report.Totals.ClosingDebitMinor,
                closingCreditMinor = report.Totals.ClosingCreditMinor,
                isBalanced = report.Totals.IsBalanced,
            },
        }));
    }

    private async Task<ToolResult> ProfitAndLossAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var (from, to) = ResolveRange(args, settings);
        var report = await new ProfitAndLossService().BuildAsync(session, from, to, cancellationToken);
        var rows = report.Rows.Select(row => new
        {
            accountId = row.AccountId.ToString("D"),
            parentId = row.ParentId?.ToString("D"),
            code = row.Code,
            name = row.Name,
            type = row.Type.ToString(),
            isGroup = row.IsGroup,
            level = row.Level,
            amountMinor = row.AmountMinor,
        }).ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            from = Iso(from),
            to = Iso(to),
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            rows,
            totals = new
            {
                revenueMinor = report.Totals.RevenueMinor,
                expensesMinor = report.Totals.ExpensesMinor,
                netProfitMinor = report.Totals.NetProfitMinor,
            },
        }));
    }

    private async Task<ToolResult> BalanceSheetAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var asOf = args.OptionalDate("asOf") ?? _today();
        var report = await new BalanceSheetService().BuildAsync(session, asOf, cancellationToken);
        var rows = report.Rows.Select(row => new
        {
            section = row.Section.ToString(),
            accountId = row.AccountId.ToString("D"),
            parentId = row.ParentId?.ToString("D"),
            code = row.Code,
            name = row.Name,
            type = row.Type.ToString(),
            isGroup = row.IsGroup,
            level = row.Level,
            amountMinor = row.AmountMinor,
            isSynthetic = row.IsSynthetic,
        }).ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            asOf = Iso(asOf),
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            rows,
            totals = new
            {
                assetsMinor = report.Totals.AssetsMinor,
                liabilitiesMinor = report.Totals.LiabilitiesMinor,
                equityMinor = report.Totals.EquityMinor,
                isBalanced = report.Totals.IsBalanced,
            },
        }));
    }

    private async Task<ToolResult> LedgerStatementAsync(
        BookSession session,
        ToolArgs args,
        CancellationToken cancellationToken)
    {
        var settings = session.Settings;
        var (from, to) = ResolveRange(args, settings);
        var accountId = args.OptionalGuid("accountId");
        var accountRef = args.OptionalString("account");
        if (accountId is not null && accountRef is not null)
        {
            throw new ToolInputException("Specify either 'accountId' or 'account', not both.");
        }

        if (accountId is null && accountRef is null)
        {
            throw new ToolInputException(
                "Provide either 'accountId' or 'account' (account code, exact name, or id).");
        }

        var accounts = await new AccountRepository(session).GetAllAsync(cancellationToken: cancellationToken);
        var account = FindAccount(accounts, accountId, accountRef);
        var report = await new LedgerService().GetAsync(
            session,
            account.Id,
            from,
            to,
            cancellationToken);
        var lines = report.Lines.Select(line => new
        {
            voucherId = line.VoucherId.ToString("D"),
            date = Iso(line.Date),
            type = line.Type.ToString(),
            number = line.Number,
            narration = line.Narration,
            reference = line.Reference,
            debitMinor = line.DebitMinor,
            creditMinor = line.CreditMinor,
            runningMinor = line.RunningMinor,
        }).ToList();

        return ToolResult.Success(AgentJson.Serialize(new
        {
            account = new
            {
                id = account.Id.ToString("D"),
                parentId = account.ParentId?.ToString("D"),
                code = account.Code,
                name = account.Name,
                type = account.Type.ToString(),
            },
            from = Iso(from),
            to = Iso(to),
            currency = settings.Currency,
            decimalPlaces = settings.DecimalPlaces,
            openingMinor = report.OpeningMinor,
            lines,
            closingMinor = report.ClosingMinor,
        }));
    }

    private (DateOnly From, DateOnly To) ResolveRange(ToolArgs args, BookSettings settings)
    {
        var today = _today();
        var fiscalStart = FiscalYear.Range(today, settings.FiscalYearStartMonth).Start;
        var from = args.OptionalDate("from") ?? fiscalStart;
        var to = args.OptionalDate("to") ?? today;
        if (from > to)
        {
            throw new ToolInputException(
                $"Invalid date range: 'from' ({Iso(from)}) must be on or before 'to' ({Iso(to)}).");
        }

        return (from, to);
    }

    private static Account FindAccount(
        IReadOnlyList<Account> accounts,
        Guid? accountId,
        string? accountRef)
    {
        Account? account = null;
        if (accountId is not null)
        {
            account = accounts.FirstOrDefault(candidate => candidate.Id == accountId.Value)
                ?? throw new ToolInputException(
                    $"Account not found for id '{accountId.Value:D}'.");
        }
        else if (accountRef is not null)
        {
            var byCode = accounts
                .Where(candidate => string.Equals(
                    candidate.Code,
                    accountRef,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (byCode.Count == 1)
            {
                account = byCode[0];
            }
            else if (Guid.TryParse(accountRef, out var parsedId))
            {
                account = accounts.FirstOrDefault(candidate => candidate.Id == parsedId)
                    ?? throw new ToolInputException(
                        $"No account matches code, name, or id '{accountRef}'.");
            }
            else
            {
                var byName = accounts
                    .Where(candidate => string.Equals(
                        candidate.Name,
                        accountRef,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (byName.Count == 0)
                {
                    throw new ToolInputException(
                        $"No account matches code, name, or id '{accountRef}'.");
                }

                if (byName.Count > 1)
                {
                    var choices = string.Join(
                        ", ",
                        byName
                            .OrderBy(candidate => candidate.Code, StringComparer.OrdinalIgnoreCase)
                            .Select(candidate => $"{candidate.Code} ({candidate.Id:D})"));
                    throw new ToolInputException(
                        $"Account name '{accountRef}' is ambiguous; use an account code or id: {choices}.");
                }

                account = byName[0];
            }
        }

        if (account is null)
        {
            throw new ToolInputException("An account is required.");
        }

        if (account.IsGroup)
        {
            throw new ToolInputException(
                $"Account '{account.Code} {account.Name}' is a group, not a posting account. " +
                "Choose a ledger account.");
        }

        return account;
    }

    private static object ToVoucherJson(
        DaybookEntry entry,
        IReadOnlyDictionary<Guid, Account> accounts)
    {
        var lines = entry.Lines.Select(line =>
        {
            accounts.TryGetValue(line.AccountId, out var account);
            return new
            {
                id = line.Id.ToString("D"),
                accountId = line.AccountId.ToString("D"),
                accountCode = account?.Code,
                accountName = account?.Name,
                amountMinor = line.AmountMinor,
                debitMinor = line.AmountMinor < 0 ? -line.AmountMinor : 0,
                creditMinor = line.AmountMinor > 0 ? line.AmountMinor : 0,
                memo = line.Memo,
            };
        }).ToList();

        return new
        {
            id = entry.VoucherId.ToString("D"),
            type = entry.Type.ToString(),
            number = entry.Number,
            date = Iso(entry.Date),
            narration = entry.Narration,
            reference = entry.Reference,
            debitMinor = entry.DebitMinor,
            creditMinor = entry.CreditMinor,
            lines,
        };
    }

    private static bool MatchesVoucher(
        DaybookEntry entry,
        string term,
        IReadOnlyDictionary<Guid, Account> accounts)
    {
        if (Contains(entry.Number, term) ||
            Contains(entry.Narration, term) ||
            Contains(entry.Reference, term))
        {
            return true;
        }

        foreach (var line in entry.Lines)
        {
            if (Contains(line.Memo, term))
            {
                return true;
            }

            if (accounts.TryGetValue(line.AccountId, out var account) &&
                (Contains(account.Code, term) || Contains(account.Name, term)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(string? value, string term) =>
        value is not null && value.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static async Task<long> CountVouchersAsync(
        BookSession session,
        CancellationToken cancellationToken)
    {
        await using var command = session.Connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM vouchers;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static string Iso(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string AvailableToolNames() =>
        string.Join(", ", ToolCatalog.Tools.Select(tool => tool.Name));
}
