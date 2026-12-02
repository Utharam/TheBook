using System.Diagnostics;
using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Data;

/// <summary>
/// Seeds the editable sample flows for a new book. Fixed accounts are resolved from
/// the starter chart of accounts by code; a sample whose required account is missing,
/// inactive, or a group is skipped with a warning rather than saved in a broken state.
/// </summary>
public static class SampleFlows
{
    public static class AccountCodes
    {
        public const string Cash = "1000";
        public const string Bank = "1010";
        public const string Sales = "4000";
    }

    public static Task SeedAsync(BookSession session, CancellationToken ct = default)
        => SeedAsync(session, onWarning: null, ct);

    public static async Task SeedAsync(
        BookSession session,
        Action<string>? onWarning,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var accounts = (await new AccountRepository(session).GetAllAsync(cancellationToken: ct))
            .ToDictionary(account => account.Code, StringComparer.Ordinal);
        var repository = new FlowTemplateRepository(session);
        var existingNames = (await repository.ListAsync(ct))
            .Select(template => template.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var sample in Definitions())
        {
            if (existingNames.Contains(sample.Name))
            {
                continue;
            }

            var problems = sample.RequiredCodes
                .Select(code => (Code: code, Problem: AccountProblem(accounts, code)))
                .Where(entry => entry.Problem is not null)
                .Select(entry => $"{entry.Code} {entry.Problem}")
                .ToArray();
            if (problems.Length > 0)
            {
                Warn($"Skipping sample flow '{sample.Name}': {string.Join("; ", problems)}.");
                continue;
            }

            await repository.SaveAsync(sample.Build(accounts), ct);
            existingNames.Add(sample.Name);
        }

        void Warn(string message)
        {
            Trace.TraceWarning(message);
            onWarning?.Invoke(message);
        }
    }

    private static IReadOnlyList<SampleDefinition> Definitions() =>
    [
        new("Cash Sale", [AccountCodes.Cash, AccountCodes.Sales], BuildCashSale),
        new("Credit Sale", [AccountCodes.Sales], BuildCreditSale),
        new("Receipt", [AccountCodes.Cash], BuildReceipt),
        new("Payment", [AccountCodes.Bank], BuildPayment),
        new("Contra", [], BuildContra),
        new("Expense", [AccountCodes.Cash], BuildExpense),
        new("General Journal", [], BuildGeneralJournal),
    ];

    private static FlowTemplate BuildCashSale(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Cash Sale",
        Category: "Sales",
        Description: "Receivable entry followed by cash receipt.",
        Variables:
        [
            AccountVariable("party", "Party", AccountType.Asset),
            TextVariable("inv-no", "Invoice No"),
            DateVariable("inv-date", "Invoice Date"),
            MoneyVariable("amount", "Amount"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Journal,
                new FlowDateBinding("inv-date"),
                "Being amount receivable towards cash sales vide invoice no [inv-no] dated [inv-date]",
                "[inv-no]",
                [
                    Debit("party", "amount"),
                    CreditFixed(accounts[AccountCodes.Sales].Id, "amount"),
                ]),
            new FlowStep(
                VoucherType.Receipt,
                new FlowDateBinding("inv-date"),
                "Being amount received towards cash sales vide invoice no [inv-no] dated [inv-date]",
                "[inv-no]",
                [
                    DebitFixed(accounts[AccountCodes.Cash].Id, "amount"),
                    Credit("party", "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowTemplate BuildCreditSale(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Credit Sale",
        Category: "Sales",
        Description: "Receivable entry for an invoice on credit.",
        Variables:
        [
            AccountVariable("party", "Party", AccountType.Asset),
            TextVariable("inv-no", "Invoice No"),
            DateVariable("inv-date", "Invoice Date"),
            MoneyVariable("amount", "Amount"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Journal,
                new FlowDateBinding("inv-date"),
                "Being amount receivable towards credit sales vide invoice no [inv-no] dated [inv-date]",
                "[inv-no]",
                [
                    Debit("party", "amount"),
                    CreditFixed(accounts[AccountCodes.Sales].Id, "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowTemplate BuildReceipt(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Receipt",
        Category: "Receipts",
        Description: "Money received from a party.",
        Variables:
        [
            AccountVariable("party", "Party", AccountType.Asset),
            TextVariable("ref", "Receipt No"),
            DateVariable("date", "Receipt Date"),
            MoneyVariable("amount", "Amount"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Receipt,
                new FlowDateBinding("date"),
                "Being amount received from [party] vide receipt no [ref] dated [date]",
                "[ref]",
                [
                    DebitFixed(accounts[AccountCodes.Cash].Id, "amount"),
                    Credit("party", "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowTemplate BuildPayment(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Payment",
        Category: "Payments",
        Description: "Money paid to a party.",
        Variables:
        [
            AccountVariable("payee", "Payee", AccountType.Liability),
            TextVariable("ref", "Voucher No"),
            DateVariable("date", "Payment Date"),
            MoneyVariable("amount", "Amount"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Payment,
                new FlowDateBinding("date"),
                "Being amount paid to [payee] vide voucher no [ref] dated [date]",
                "[ref]",
                [
                    Debit("payee", "amount"),
                    CreditFixed(accounts[AccountCodes.Bank].Id, "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowTemplate BuildContra(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Contra",
        Category: "Transfers",
        Description: "Transfer between cash and bank accounts.",
        Variables:
        [
            AccountVariable("from", "From Account", AccountType.Asset),
            AccountVariable("to", "To Account", AccountType.Asset),
            TextVariable("ref", "Voucher No"),
            DateVariable("date", "Transfer Date"),
            MoneyVariable("amount", "Amount"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Contra,
                new FlowDateBinding("date"),
                "Being amount transferred from [from] to [to] vide contra voucher no [ref] dated [date]",
                "[ref]",
                [
                    Debit("to", "amount"),
                    Credit("from", "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowTemplate BuildExpense(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Expense",
        Category: "Expenses",
        Description: "An expense paid in cash.",
        Variables:
        [
            AccountVariable("expense", "Expense Account", AccountType.Expense),
            TextVariable("ref", "Voucher No"),
            DateVariable("date", "Expense Date"),
            MoneyVariable("amount", "Amount"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Payment,
                new FlowDateBinding("date"),
                "Being [expense] paid vide voucher no [ref] dated [date]",
                "[ref]",
                [
                    Debit("expense", "amount"),
                    CreditFixed(accounts[AccountCodes.Cash].Id, "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowTemplate BuildGeneralJournal(IReadOnlyDictionary<string, Account> accounts) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "General Journal",
        Category: "General",
        Description: "A free-form two-leg journal entry.",
        Variables:
        [
            AccountVariable("debit", "Debit Account"),
            AccountVariable("credit", "Credit Account"),
            DateVariable("date", "Date"),
            MoneyVariable("amount", "Amount"),
            TextVariable("ref", "Reference"),
            TextVariable("narration", "Narration"),
        ],
        Steps:
        [
            new FlowStep(
                VoucherType.Journal,
                new FlowDateBinding("date"),
                "[narration]",
                "[ref]",
                [
                    Debit("debit", "amount"),
                    Credit("credit", "amount"),
                ]),
        ],
        IsActive: true);

    private static FlowVariable AccountVariable(string key, string label, AccountType? type = null) =>
        new(
            key,
            label,
            FlowVariableType.Account,
            Required: true,
            DefaultValue: null,
            new AccountConstraint(type, ParentAccountId: null, LeafOnly: true, ActiveOnly: true));

    private static FlowVariable TextVariable(string key, string label) =>
        new(key, label, FlowVariableType.Text, Required: true, DefaultValue: null, AccountConstraint: null);

    private static FlowVariable DateVariable(string key, string label) =>
        new(key, label, FlowVariableType.Date, Required: true, DefaultValue: null, AccountConstraint: null);

    private static FlowVariable MoneyVariable(string key, string label) =>
        new(key, label, FlowVariableType.Money, Required: true, DefaultValue: null, AccountConstraint: null);

    private static FlowLine Debit(string accountKey, string amountKey) =>
        new(FlowAccountBinding.Variable(accountKey), DebitCredit.Debit, FlowAmountBinding.Variable(amountKey), null);

    private static FlowLine Credit(string accountKey, string amountKey) =>
        new(FlowAccountBinding.Variable(accountKey), DebitCredit.Credit, FlowAmountBinding.Variable(amountKey), null);

    private static FlowLine DebitFixed(Guid accountId, string amountKey) =>
        new(FlowAccountBinding.Fixed(accountId), DebitCredit.Debit, FlowAmountBinding.Variable(amountKey), null);

    private static FlowLine CreditFixed(Guid accountId, string amountKey) =>
        new(FlowAccountBinding.Fixed(accountId), DebitCredit.Credit, FlowAmountBinding.Variable(amountKey), null);

    private static string? AccountProblem(
        IReadOnlyDictionary<string, Account> accounts,
        string code)
    {
        if (!accounts.TryGetValue(code, out var account))
        {
            return "is missing from the chart of accounts";
        }

        if (account.IsGroup)
        {
            return "is a group account";
        }

        return account.IsActive ? null : "is inactive";
    }

    private sealed record SampleDefinition(
        string Name,
        IReadOnlyList<string> RequiredCodes,
        Func<IReadOnlyDictionary<string, Account>, FlowTemplate> Build);
}
