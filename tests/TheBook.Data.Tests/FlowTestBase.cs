using Dapper;
using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Data.Tests;

/// <summary>
/// Shared fixtures for flow posting tests: a book starting on 2026-04-01 with
/// Cash, Bank, Accounts Receivable, and Sales accounts, plus the Cash Sale flow.
/// </summary>
public abstract class FlowTestBase : BookTest
{
    protected Guid CashId { get; private set; }

    protected Guid BankId { get; private set; }

    protected Guid ReceivableId { get; private set; }

    protected Guid SalesId { get; private set; }

    protected static new BookSettings Settings() =>
        new("Test Books", "USD", 2, 1, new DateOnly(2026, 4, 1));

    protected async Task SeedCashSalesAccounts(BookSession session)
    {
        var repository = new AccountRepository(session);
        CashId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1000", "Cash", AccountType.Asset, false, true, null))).Id;
        BankId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1010", "Bank", AccountType.Asset, false, true, null))).Id;
        ReceivableId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "1100", "Accounts Receivable", AccountType.Asset, false, true, null))).Id;
        SalesId = (await repository.InsertAsync(
            new Account(Guid.NewGuid(), null, "4000", "Sales", AccountType.Revenue, false, true, null))).Id;
    }

    protected FlowTemplate CashSaleTemplate() => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Cash Sale",
        Category: "Sales",
        Description: "Receivable entry followed by cash receipt.",
        Variables: new FlowVariable[]
        {
            new("party", "Party", FlowVariableType.Account, true, null,
                new AccountConstraint(AccountType.Asset, null, LeafOnly: true, ActiveOnly: true)),
            new("inv-no", "Invoice No", FlowVariableType.Text, true, null, null),
            new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
            new("amount", "Amount", FlowVariableType.Money, true, null, null),
        },
        Steps: new FlowStep[]
        {
            new(VoucherType.Journal, new FlowDateBinding("inv-date"),
                "Being amount receivable towards cash sales vide invoice no [inv-no] dated [inv-date]",
                "[inv-no]",
                new FlowLine[]
                {
                    new(FlowAccountBinding.Variable("party"), DebitCredit.Debit, FlowAmountBinding.Variable("amount"), null),
                    new(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount"), null),
                }),
            new(VoucherType.Receipt, new FlowDateBinding("inv-date"),
                "Being amount received towards cash sales vide invoice no [inv-no] dated [inv-date]",
                "[inv-no]",
                new FlowLine[]
                {
                    new(FlowAccountBinding.Fixed(CashId), DebitCredit.Debit, FlowAmountBinding.Variable("amount"), null),
                    new(FlowAccountBinding.Variable("party"), DebitCredit.Credit, FlowAmountBinding.Variable("amount"), null),
                }),
        },
        IsActive: true);

    protected async Task<FlowTemplate> SaveCashSaleTemplate(BookSession session, bool breakStepTwo = false)
    {
        var template = CashSaleTemplate();
        await new FlowTemplateRepository(session).SaveAsync(template);

        if (breakStepTwo)
        {
            // The template itself is valid; the trigger forces the second voucher
            // insert to fail so the test can prove the whole flow rolls back.
            await session.Connection.ExecuteAsync(
                """
                CREATE TRIGGER fail_receipt_insert
                BEFORE INSERT ON vouchers
                WHEN NEW.type = 'Receipt'
                BEGIN
                    SELECT RAISE(ABORT, 'forced step two failure');
                END;
                """);
        }

        return template;
    }

    protected FlowInputs CashSaleInputs(
        long amountMinor,
        Guid? party = null,
        string invoiceNo = "INV-001",
        DateOnly? invoiceDate = null) => new(
        new Dictionary<string, Guid> { ["party"] = party ?? ReceivableId },
        new Dictionary<string, string> { ["inv-no"] = invoiceNo },
        new Dictionary<string, DateOnly> { ["inv-date"] = invoiceDate ?? new DateOnly(2026, 4, 5) },
        new Dictionary<string, long> { ["amount"] = amountMinor });
}
