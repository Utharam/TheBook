using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

/// <summary>
/// Shared accounts, settings, and the Cash Sale flow used by the flow tests.
/// </summary>
internal static class FlowFixture
{
    public static readonly Guid CashId = new("00000000-0000-0000-0000-000000000001");
    public static readonly Guid SalesId = new("00000000-0000-0000-0000-000000000002");
    public static readonly Guid GroupId = new("00000000-0000-0000-0000-000000000003");
    public static readonly Guid InactiveId = new("00000000-0000-0000-0000-000000000004");
    public static readonly Guid TemplateId = new("00000000-0000-0000-0000-000000000010");

    public static IReadOnlyDictionary<Guid, Account> Accounts() => new[]
    {
        new Account(CashId, null, "1000", "Cash", AccountType.Asset, false, true, null),
        new Account(SalesId, null, "4000", "Sales", AccountType.Revenue, false, true, null),
        new Account(GroupId, null, "1100", "Current Assets", AccountType.Asset, true, true, null),
        new Account(InactiveId, null, "1050", "Closed Bank", AccountType.Asset, false, false, null),
    }.ToDictionary(a => a.Id);

    public static BookSettings Settings() => new("Test Book", "USD", 2, 4, new DateOnly(2026, 4, 1));

    public static FlowTemplate CashSale() => new(
        Version: 1,
        Id: TemplateId,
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

    public static string CashSaleJson() => """
        {
          "version": 1,
          "id": "00000000-0000-0000-0000-000000000010",
          "name": "Cash Sale",
          "category": "Sales",
          "description": "Receivable entry followed by cash receipt.",
          "isActive": true,
          "variables": [
            { "key": "party", "label": "Party", "type": "account", "required": true,
              "accountType": "Asset", "leafOnly": true, "activeOnly": true },
            { "key": "inv-no", "label": "Invoice No", "type": "text", "required": true },
            { "key": "inv-date", "label": "Invoice Date", "type": "date", "required": true },
            { "key": "amount", "label": "Amount", "type": "money", "required": true }
          ],
          "steps": [
            {
              "type": "Journal",
              "date": { "kind": "variable", "key": "inv-date" },
              "narration": "Being amount receivable towards cash sales vide invoice no [inv-no] dated [inv-date]",
              "reference": "[inv-no]",
              "lines": [
                { "account": { "kind": "variable", "key": "party" }, "side": "debit",
                  "amount": { "kind": "variable", "key": "amount" } },
                { "account": { "kind": "fixed", "accountId": "00000000-0000-0000-0000-000000000002" }, "side": "credit",
                  "amount": { "kind": "variable", "key": "amount" } }
              ]
            },
            {
              "type": "Receipt",
              "date": { "kind": "variable", "key": "inv-date" },
              "narration": "Being amount received towards cash sales vide invoice no [inv-no] dated [inv-date]",
              "reference": "[inv-no]",
              "lines": [
                { "account": { "kind": "fixed", "accountId": "00000000-0000-0000-0000-000000000001" }, "side": "debit",
                  "amount": { "kind": "variable", "key": "amount" } },
                { "account": { "kind": "variable", "key": "party" }, "side": "credit",
                  "amount": { "kind": "variable", "key": "amount" } }
              ]
            }
          ]
        }
        """;

    public static FlowInputs CashSaleInputs(
        Guid? party = null,
        long? amountMinor = 100000,
        string? invoiceNo = "INV-001",
        DateOnly? invoiceDate = null)
    {
        var accounts = new Dictionary<string, Guid>();
        if (party is { } partyId)
            accounts["party"] = partyId;

        var texts = new Dictionary<string, string>();
        if (invoiceNo is { } invoice)
            texts["inv-no"] = invoice;

        var dates = new Dictionary<string, DateOnly>
        {
            ["inv-date"] = invoiceDate ?? new DateOnly(2026, 4, 5)
        };

        var money = new Dictionary<string, long>();
        if (amountMinor is { } amount)
            money["amount"] = amount;

        return new FlowInputs(accounts, texts, dates, money);
    }
}
