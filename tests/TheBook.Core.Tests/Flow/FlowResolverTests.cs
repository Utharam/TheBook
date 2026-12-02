using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

public class FlowResolverTests
{
    private static Guid CashId => FlowFixture.CashId;
    private static Guid SalesId => FlowFixture.SalesId;
    private static Guid GroupId => FlowFixture.GroupId;
    private static Guid InactiveId => FlowFixture.InactiveId;

    private static IReadOnlyDictionary<Guid, Account> Accounts() => FlowFixture.Accounts();
    private static BookSettings Settings() => FlowFixture.Settings();

    private static FlowLine Leg(FlowAccountBinding account, DebitCredit side, FlowAmountBinding amount)
        => new(account, side, amount, null);

    [Fact]
    public void Resolver_builds_two_balanced_vouchers_and_reuses_party()
    {
        var template = FlowFixture.CashSale();
        var inputs = FlowFixture.CashSaleInputs(party: CashId, amountMinor: 100000);

        var result = FlowResolver.Resolve(template, inputs, Accounts(), Settings());

        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Vouchers.Count);
        Assert.All(result.Vouchers, v => Assert.Equal(0L, v.Lines.Sum(l => l.AmountMinor)));
        Assert.Equal(VoucherType.Journal, result.Vouchers[0].Type);
        Assert.Equal(VoucherType.Receipt, result.Vouchers[1].Type);
        Assert.All(result.Vouchers, v => Assert.Equal(new DateOnly(2026, 4, 5), v.Date));
        Assert.Contains(result.Vouchers[0].Lines, l => l.AccountId == CashId && l.AmountMinor == -100000);
        Assert.Contains(result.Vouchers[1].Lines, l => l.AccountId == CashId && l.AmountMinor == 100000);
    }

    [Fact]
    public void Resolver_rejects_zero_and_negative_money()
    {
        var zero = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: CashId, amountMinor: 0), Accounts(), Settings());
        var negative = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: CashId, amountMinor: -1), Accounts(), Settings());

        Assert.NotEmpty(zero.Errors);
        Assert.NotEmpty(negative.Errors);
        Assert.Empty(zero.Vouchers);
        Assert.Empty(negative.Vouchers);
    }

    [Fact]
    public void Resolver_rejects_missing_inputs()
    {
        var noParty = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: null), Accounts(), Settings());
        Assert.Contains(noParty.Errors, e => e.Contains("'party'"));

        var noAmount = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: CashId, amountMinor: null), Accounts(), Settings());
        Assert.Contains(noAmount.Errors, e => e.Contains("'amount'"));

        Assert.Empty(noParty.Vouchers);
        Assert.Empty(noAmount.Vouchers);
    }

    [Fact]
    public void Resolver_rejects_inactive_group_and_unknown_fixed_accounts()
    {
        var inactive = SingleStepTemplate(FlowAccountBinding.Fixed(InactiveId));
        var group = SingleStepTemplate(FlowAccountBinding.Fixed(GroupId));
        var unknown = SingleStepTemplate(FlowAccountBinding.Fixed(Guid.NewGuid()));

        var inactiveResult = FlowResolver.Resolve(inactive, FixedInputs(), Accounts(), Settings());
        var groupResult = FlowResolver.Resolve(group, FixedInputs(), Accounts(), Settings());
        var unknownResult = FlowResolver.Resolve(unknown, FixedInputs(), Accounts(), Settings());

        Assert.Contains(inactiveResult.Errors, e => e.Contains("inactive"));
        Assert.Contains(groupResult.Errors, e => e.Contains("group"));
        Assert.Contains(unknownResult.Errors, e => e.Contains("unknown account"));
        Assert.All(new[] { inactiveResult, groupResult, unknownResult }, r => Assert.Empty(r.Vouchers));
    }

    [Fact]
    public void Resolver_enforces_account_constraints()
    {
        // The party variable is constrained to Asset, leaf, active.
        var wrongType = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: SalesId, amountMinor: 100000), Accounts(), Settings());
        Assert.Contains(wrongType.Errors, e => e.Contains("not of type"));

        var group = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: GroupId, amountMinor: 100000), Accounts(), Settings());
        Assert.Contains(group.Errors, e => e.Contains("group"));

        var inactive = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: InactiveId, amountMinor: 100000), Accounts(), Settings());
        Assert.Contains(inactive.Errors, e => e.Contains("inactive"));
    }

    [Fact]
    public void Resolver_enforces_parent_subtree_and_leaf_constraints()
    {
        var parentId = new Guid("00000000-0000-0000-0000-000000000021");
        var childId = new Guid("00000000-0000-0000-0000-000000000022");
        var otherId = new Guid("00000000-0000-0000-0000-000000000023");
        var accounts = new Dictionary<Guid, Account>(FlowFixture.Accounts())
        {
            [parentId] = new Account(parentId, null, "1100", "Bank Parent", AccountType.Asset, false, true, null),
            [childId] = new Account(childId, parentId, "1110", "Bank Child", AccountType.Asset, false, true, null),
            [otherId] = new Account(otherId, null, "1200", "Other Asset", AccountType.Asset, false, true, null),
        };

        // Bank Parent has a child, so a leaf-only constraint must reject it.
        var notLeaf = FlowResolver.Resolve(FlowFixture.CashSale(), FlowFixture.CashSaleInputs(party: parentId, amountMinor: 100000), accounts, Settings());
        Assert.Contains(notLeaf.Errors, e => e.Contains("leaf"));

        // A subtree constraint accepts the child and rejects an account outside the subtree.
        var subtreeTemplate = FlowFixture.CashSale() with
        {
            Variables = new FlowVariable[]
            {
                new("party", "Party", FlowVariableType.Account, true, null,
                    new AccountConstraint(AccountType.Asset, parentId, LeafOnly: false, ActiveOnly: true)),
                new("inv-no", "Invoice No", FlowVariableType.Text, true, null, null),
                new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
                new("amount", "Amount", FlowVariableType.Money, true, null, null),
            }
        };

        var outside = FlowResolver.Resolve(subtreeTemplate, FlowFixture.CashSaleInputs(party: otherId, amountMinor: 100000), accounts, Settings());
        Assert.Contains(outside.Errors, e => e.Contains("parent"));

        var inside = FlowResolver.Resolve(subtreeTemplate, FlowFixture.CashSaleInputs(party: childId, amountMinor: 100000), accounts, Settings());
        Assert.Empty(inside.Errors);
    }

    [Fact]
    public void Resolver_renders_narration_reference_and_memo()
    {
        var cashSale = FlowFixture.CashSale();
        var template = cashSale with
        {
            Steps = new FlowStep[]
            {
                cashSale.Steps[0] with
                {
                    Lines = new FlowLine[]
                    {
                        cashSale.Steps[0].Lines[0] with { Memo = "Party [party] invoice [inv-no]" },
                        cashSale.Steps[0].Lines[1],
                    }
                },
                cashSale.Steps[1],
            }
        };

        var result = FlowResolver.Resolve(template, FlowFixture.CashSaleInputs(party: CashId, amountMinor: 100000), Accounts(), Settings());

        Assert.Empty(result.Errors);
        Assert.Equal("Being amount receivable towards cash sales vide invoice no INV-001 dated 2026-04-05", result.Vouchers[0].Narration);
        Assert.Equal("INV-001", result.Vouchers[0].Reference);
        Assert.Equal("Party Cash invoice INV-001", result.Vouchers[0].Lines[0].Memo);
    }

    [Fact]
    public void Resolver_returns_no_vouchers_when_any_step_fails()
    {
        var inputs = FlowFixture.CashSaleInputs(party: InactiveId, amountMinor: 100000);

        var result = FlowResolver.Resolve(FlowFixture.CashSale(), inputs, Accounts(), Settings());

        Assert.NotEmpty(result.Errors);
        Assert.Empty(result.Vouchers);
    }

    [Fact]
    public void Resolver_rejects_dates_before_books_start()
    {
        var inputs = FlowFixture.CashSaleInputs(party: CashId, amountMinor: 100000, invoiceDate: new DateOnly(2026, 3, 31));

        var result = FlowResolver.Resolve(FlowFixture.CashSale(), inputs, Accounts(), Settings());

        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Contains("books start date"));
        Assert.Empty(result.Vouchers);
    }

    [Fact]
    public void Resolver_uses_fixed_amounts()
    {
        var template = new FlowTemplate(
            Version: 1,
            Id: Guid.NewGuid(),
            Name: "Fixed Amount",
            Category: "Test",
            Description: null,
            Variables: new FlowVariable[]
            {
                new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
            },
            Steps: new FlowStep[]
            {
                new(VoucherType.Journal, new FlowDateBinding("inv-date"), null, null, new FlowLine[]
                {
                    Leg(FlowAccountBinding.Fixed(CashId), DebitCredit.Debit, FlowAmountBinding.Fixed(12345)),
                    Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Fixed(12345)),
                }),
            },
            IsActive: true);
        var inputs = new FlowInputs(
            new Dictionary<string, Guid>(),
            new Dictionary<string, string>(),
            new Dictionary<string, DateOnly> { ["inv-date"] = new DateOnly(2026, 4, 5) },
            new Dictionary<string, long>());

        var result = FlowResolver.Resolve(template, inputs, Accounts(), Settings());

        Assert.Empty(result.Errors);
        var debit = Assert.Single(result.Vouchers[0].Lines, l => l.AmountMinor < 0);
        Assert.Equal(CashId, debit.AccountId);
        Assert.Equal(-12345, debit.AmountMinor);
    }

    [Fact]
    public void Resolver_does_not_hang_on_account_cycles()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var root = Guid.NewGuid();
        var accounts = new Dictionary<Guid, Account>
        {
            [a] = new(a, b, "9000", "Cycle A", AccountType.Asset, false, true, null),
            [b] = new(b, a, "9001", "Cycle B", AccountType.Asset, false, true, null),
            [root] = new(root, null, "9100", "Constraint Root", AccountType.Asset, true, true, null),
            [SalesId] = new(SalesId, null, "4000", "Sales", AccountType.Revenue, false, true, null),
        };
        var template = new FlowTemplate(
            Version: 1,
            Id: Guid.NewGuid(),
            Name: "Cycle",
            Category: "Test",
            Description: null,
            Variables: new FlowVariable[]
            {
                new("party", "Party", FlowVariableType.Account, true, null,
                    new AccountConstraint(null, root, false, true)),
                new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
                new("amount", "Amount", FlowVariableType.Money, true, null, null),
            },
            Steps: new FlowStep[]
            {
                new(VoucherType.Journal, new FlowDateBinding("inv-date"), null, null, new FlowLine[]
                {
                    Leg(FlowAccountBinding.Variable("party"), DebitCredit.Debit, FlowAmountBinding.Variable("amount")),
                    Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount")),
                }),
            },
            IsActive: true);
        var inputs = new FlowInputs(
            new Dictionary<string, Guid> { ["party"] = a },
            new Dictionary<string, string>(),
            new Dictionary<string, DateOnly> { ["inv-date"] = new DateOnly(2026, 4, 5) },
            new Dictionary<string, long> { ["amount"] = 100 });

        var result = FlowResolver.Resolve(template, inputs, accounts, Settings());

        Assert.NotEmpty(result.Errors);
        Assert.Empty(result.Vouchers);
    }

    private static FlowTemplate SingleStepTemplate(FlowAccountBinding debitAccount) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Single Step",
        Category: "Test",
        Description: null,
        Variables: new FlowVariable[]
        {
            new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
        },
        Steps: new FlowStep[]
        {
            new(VoucherType.Journal, new FlowDateBinding("inv-date"), null, null, new FlowLine[]
            {
                Leg(debitAccount, DebitCredit.Debit, FlowAmountBinding.Fixed(100)),
                Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Fixed(100)),
            }),
        },
        IsActive: true);

    private static FlowInputs FixedInputs() => new(
        new Dictionary<string, Guid>(),
        new Dictionary<string, string>(),
        new Dictionary<string, DateOnly> { ["inv-date"] = new DateOnly(2026, 4, 5) },
        new Dictionary<string, long>());
}
