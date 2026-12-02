using System.Data;
using System.Globalization;
using TheBook.Core;

namespace TheBook.Data.ImportExport;

/// <summary>
/// The outcome of a CSV import: either rows were applied or the book was
/// left untouched and the errors explain why. An import is all-or-nothing.
/// </summary>
public sealed record CsvImportResult(bool Success, int Imported, IReadOnlyList<string> Errors)
{
    public static CsvImportResult Ok(int imported) => new(true, imported, []);

    public static CsvImportResult Fail(IReadOnlyList<string> errors) => new(false, 0, errors);
}

/// <summary>
/// Imports a chart of accounts and opening balances from CSV. Rows are
/// validated in full before anything is written, and each import runs in one
/// transaction, so a bad file cannot leave half a chart behind.
/// </summary>
public static class CsvImporter
{
    private static readonly CsvImportProvider Provider = new();

    /// <summary>
    /// Imports accounts from columns code/name/type/parent/group/active.
    /// The parent column holds the parent's account code, which may be an
    /// existing account or another row in the file.
    /// </summary>
    public static async Task<CsvImportResult> ImportChartOfAccountsAsync(
        BookSession session,
        Stream csv,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(csv);

        var rows = Provider.Parse(csv);
        if (rows.Count == 0)
        {
            return CsvImportResult.Fail(["The file contains no account rows."]);
        }

        var parsed = new List<CoaRow>();
        var errors = new List<string>();
        var fileCodes = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < rows.Count; i++)
        {
            var rowNumber = i + 2; // 1-based, after the header row.
            var values = rows[i].Values;

            var code = Get(values, "code")?.Trim() ?? string.Empty;
            var name = Get(values, "name")?.Trim() ?? string.Empty;
            var typeText = Get(values, "type")?.Trim() ?? string.Empty;
            var parent = Get(values, "parent")?.Trim() ?? string.Empty;
            var groupText = Get(values, "group")?.Trim() ?? string.Empty;
            var activeText = Get(values, "active")?.Trim() ?? string.Empty;

            if (code.Length == 0)
            {
                errors.Add($"Row {rowNumber}: the account code is required.");
                continue;
            }

            if (name.Length == 0)
            {
                errors.Add($"Row {rowNumber}: the account name is required.");
                continue;
            }

            if (fileCodes.ContainsKey(code))
            {
                errors.Add($"Row {rowNumber}: the code '{code}' appears twice in the file.");
                continue;
            }

            fileCodes[code] = i;

            if (!Enum.TryParse<AccountType>(typeText, ignoreCase: true, out var type) ||
                !Enum.IsDefined(type))
            {
                errors.Add($"Row {rowNumber}: '{typeText}' is not a known account type.");
                continue;
            }

            var group = false;
            if (groupText.Length > 0 &&
                !TryParseFlag(groupText, out group))
            {
                errors.Add($"Row {rowNumber}: '{groupText}' is not a valid group flag.");
                continue;
            }

            var active = true;
            if (activeText.Length > 0 &&
                !TryParseFlag(activeText, out active))
            {
                errors.Add($"Row {rowNumber}: '{activeText}' is not a valid active flag.");
                continue;
            }

            parsed.Add(new CoaRow(rowNumber, code, name, type, parent, group, active));
        }

        // Parents must exist in the file or the book, and the file's own
        // parent chain must not loop.
        var existingAccounts = await new AccountRepository(session)
            .GetAllAsync(null, cancellationToken);
        var existingCodes = existingAccounts
            .ToDictionary(account => account.Code, account => account.Id, StringComparer.Ordinal);
        var existingByCode = existingAccounts
            .ToDictionary(account => account.Code, StringComparer.Ordinal);
        var rowByCode = parsed.ToDictionary(row => row.Code, StringComparer.Ordinal);

        foreach (var row in parsed)
        {
            if (existingCodes.ContainsKey(row.Code))
            {
                errors.Add(
                    $"Row {row.RowNumber}: the code '{row.Code}' already exists in the book.");
            }

            if (row.Parent.Length == 0)
            {
                continue;
            }

            if (string.Equals(row.Parent, row.Code, StringComparison.Ordinal))
            {
                errors.Add($"Row {row.RowNumber}: the account '{row.Code}' cannot be its own parent.");
                continue;
            }

            if (rowByCode.TryGetValue(row.Parent, out var parentRow))
            {
                ValidateParent(row, parentRow.Group, parentRow.Type, errors);
                continue;
            }

            if (existingByCode.TryGetValue(row.Parent, out var existingParent))
            {
                ValidateParent(row, existingParent.IsGroup, existingParent.Type, errors);
                continue;
            }

            errors.Add($"Row {row.RowNumber}: the parent account '{row.Parent}' does not exist.");
        }

        foreach (var row in parsed)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal) { row.Code };
            var current = row.Parent;
            while (current.Length > 0 && rowByCode.TryGetValue(current, out var parentRow))
            {
                if (!visited.Add(parentRow.Code))
                {
                    errors.Add($"Row {row.RowNumber}: the parent chain starting at '{row.Code}' loops.");
                    break;
                }

                current = parentRow.Parent;
            }
        }

        if (errors.Count > 0)
        {
            return CsvImportResult.Fail(errors);
        }

        // Foreign keys require parents to exist before children. Sort the file
        // rows topologically so a child listed above its parent still imports.
        var ordered = new List<CoaRow>(parsed.Count);
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        void Visit(CoaRow row)
        {
            if (state.TryGetValue(row.Code, out var currentState))
            {
                if (currentState == 1)
                {
                    errors.Add($"Row {row.RowNumber}: the parent chain starting at '{row.Code}' loops.");
                }

                return;
            }

            state[row.Code] = 1;
            if (row.Parent.Length > 0 &&
                rowByCode.TryGetValue(row.Parent, out var parentRow))
            {
                Visit(parentRow);
            }

            state[row.Code] = 2;
            ordered.Add(row);
        }

        foreach (var row in parsed)
        {
            Visit(row);
        }

        if (errors.Count > 0)
        {
            return CsvImportResult.Fail(errors);
        }

        await using var tx = session.Connection.BeginTransaction(
            IsolationLevel.Serializable,
            deferred: false);
        try
        {
            var repository = new AccountRepository(session);
            var insertedCodes = new Dictionary<string, Guid>(
                existingCodes.ToDictionary(pair => pair.Key, pair => pair.Value),
                StringComparer.Ordinal);

            foreach (var row in ordered)
            {
                var account = new Account(
                    Guid.NewGuid(),
                    row.Parent.Length == 0 ? null : insertedCodes[row.Parent],
                    row.Code,
                    row.Name,
                    row.Type,
                    row.Group,
                    row.Active,
                    null);
                await repository.InsertAsync(account, tx, cancellationToken);
                insertedCodes[row.Code] = account.Id;
            }

            await tx.CommitAsync(cancellationToken);
            return CsvImportResult.Ok(parsed.Count);
        }
        catch
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // The transaction was already completed; nothing to undo.
            }

            throw;
        }
    }

    /// <summary>
    /// Imports opening balances from columns code/debit/credit and posts the
    /// balanced Opening voucher dated one day before the books start date.
    /// </summary>
    public static async Task<CsvImportResult> ImportOpeningBalancesAsync(
        BookSession session,
        Stream csv,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(csv);

        var rows = Provider.Parse(csv);
        if (rows.Count == 0)
        {
            return CsvImportResult.Fail(["The file contains no opening balance rows."]);
        }

        var accounts = (await new AccountRepository(session)
                .GetAllAsync(null, cancellationToken))
            .ToDictionary(account => account.Code, StringComparer.Ordinal);

        var errors = new List<string>();
        var inputs = new List<OpeningBalanceInput>();

        for (var i = 0; i < rows.Count; i++)
        {
            var rowNumber = i + 2;
            var values = rows[i].Values;

            var code = Get(values, "code")?.Trim() ?? string.Empty;
            var debitText = Get(values, "debit")?.Trim() ?? string.Empty;
            var creditText = Get(values, "credit")?.Trim() ?? string.Empty;

            if (code.Length == 0)
            {
                errors.Add($"Row {rowNumber}: the account code is required.");
                continue;
            }

            if (!accounts.TryGetValue(code, out var account))
            {
                errors.Add($"Row {rowNumber}: no account with the code '{code}' exists.");
                continue;
            }

            if (account.IsGroup)
            {
                errors.Add($"Row {rowNumber}: '{code}' is a group account and cannot carry a balance.");
                continue;
            }

            if (!account.IsActive)
            {
                errors.Add($"Row {rowNumber}: the account '{code}' is inactive.");
                continue;
            }

            var hasDebit = debitText.Length > 0;
            var hasCredit = creditText.Length > 0;
            if (hasDebit == hasCredit)
            {
                errors.Add(
                    $"Row {rowNumber}: exactly one of debit or credit must be filled in.");
                continue;
            }

            var text = hasDebit ? debitText : creditText;
            if (!OpeningBalanceAmount.TryParseMinor(
                    text,
                    session.Settings.DecimalPlaces,
                    CultureInfo.InvariantCulture,
                    out var minor) ||
                minor <= 0)
            {
                errors.Add(
                    $"Row {rowNumber}: '{text}' is not a valid positive amount at " +
                    $"{session.Settings.DecimalPlaces} decimal places.");
                continue;
            }

            inputs.Add(new OpeningBalanceInput(
                account.Id,
                hasDebit ? DebitCredit.Debit : DebitCredit.Credit,
                minor));
        }

        if (errors.Count > 0)
        {
            return CsvImportResult.Fail(errors);
        }

        var accountsById = accounts.Values.ToDictionary(account => account.Id);
        var build = OpeningBalanceBuilder.Build(inputs, accountsById, session.Settings);
        if (!build.IsBalanced || build.Draft is null)
        {
            return CsvImportResult.Fail([.. build.Errors]);
        }

        var post = await new PostingService(session).PostOpeningAsync(build.Draft, cancellationToken);
        return post.Success
            ? CsvImportResult.Ok(inputs.Count)
            : CsvImportResult.Fail(post.Errors);
    }

    private static string? Get(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) ? value : null;

    private static bool TryParseFlag(string text, out bool value)
    {
        switch (text.ToUpperInvariant())
        {
            case "TRUE":
            case "1":
            case "YES":
            case "Y":
                value = true;
                return true;
            case "FALSE":
            case "0":
            case "NO":
            case "N":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static void ValidateParent(
        CoaRow row,
        bool parentIsGroup,
        AccountType parentType,
        List<string> errors)
    {
        if (!parentIsGroup)
        {
            errors.Add(
                $"Row {row.RowNumber}: the parent account '{row.Parent}' is a posting account; " +
                "only group accounts can be parents.");
        }
        else if (parentType != row.Type)
        {
            errors.Add(
                $"Row {row.RowNumber}: the account type {row.Type} does not match " +
                $"its parent group's type {parentType}.");
        }
    }

    private sealed record CoaRow(
        int RowNumber,
        string Code,
        string Name,
        AccountType Type,
        string Parent,
        bool Group,
        bool Active);
}
