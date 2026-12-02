using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

public class FlowValidatorTests
{
    private static Guid CashId => FlowFixture.CashId;
    private static Guid SalesId => FlowFixture.SalesId;
    private static Guid GroupId => FlowFixture.GroupId;
    private static Guid InactiveId => FlowFixture.InactiveId;

    private static IReadOnlyDictionary<Guid, Account> Accounts() => FlowFixture.Accounts();
    private static BookSettings Settings() => FlowFixture.Settings();

    private static FlowValidationResult Validate(FlowTemplate template)
        => FlowTemplateValidator.Validate(template, Accounts(), Settings());

    private static FlowTemplate SingleStep(params FlowLine[] lines) => new(
        Version: 1,
        Id: Guid.NewGuid(),
        Name: "Single Step",
        Category: "Test",
        Description: null,
        Variables: new FlowVariable[]
        {
            new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
            new("party", "Party", FlowVariableType.Account, true, null, null),
            new("amount", "Amount", FlowVariableType.Money, true, null, null),
        },
        Steps: new FlowStep[]
        {
            new(VoucherType.Journal, new FlowDateBinding("inv-date"), "Narration [party] [amount] [NEFT]", "[inv-no]", lines),
        },
        IsActive: true);

    private static FlowLine Leg(FlowAccountBinding account, DebitCredit side, FlowAmountBinding amount)
        => new(account, side, amount, null);

    [Fact]
    public void Validator_accepts_cash_sale_without_warnings()
    {
        var result = Validate(FlowFixture.CashSale());

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Validator_rejects_duplicate_keys()
    {
        var template = FlowFixture.CashSale() with
        {
            Variables = new FlowVariable[]
            {
                new("party", "Party", FlowVariableType.Account, true, null, null),
                new("inv-no", "Invoice No", FlowVariableType.Text, true, null, null),
                new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
                new("amount", "Amount", FlowVariableType.Money, true, null, null),
                new("amount", "Amount Again", FlowVariableType.Money, true, null, null),
            }
        };

        var result = Validate(template);

        Assert.Contains(result.Errors, e => e.Contains("Duplicate variable key 'amount'."));
    }

    [Fact]
    public void Validator_rejects_missing_binding()
    {
        var template = FlowFixture.CashSale() with
        {
            Variables = new FlowVariable[]
            {
                new("inv-no", "Invoice No", FlowVariableType.Text, true, null, null),
                new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
                new("amount", "Amount", FlowVariableType.Money, true, null, null),
            }
        };

        var result = Validate(template);

        Assert.Contains(result.Errors, e => e.Contains("undefined account variable 'party'"));
    }

    [Fact]
    public void Validator_rejects_wrong_type_binding()
    {
        var template = FlowFixture.CashSale() with
        {
            Variables = new FlowVariable[]
            {
                new("party", "Party", FlowVariableType.Account, true, null, null),
                new("inv-no", "Invoice No", FlowVariableType.Text, true, null, null),
                new("inv-date", "Invoice Date", FlowVariableType.Text, true, null, null),
                new("amount", "Amount", FlowVariableType.Text, true, null, null),
            }
        };

        var result = Validate(template);

        Assert.Contains(result.Errors, e => e.Contains("'amount' is not a money variable"));
        Assert.Contains(result.Errors, e => e.Contains("'inv-date' is not a date variable"));
    }

    [Fact]
    public void Validator_warns_on_unknown_token()
    {
        var result = Validate(SingleStep(
            Leg(FlowAccountBinding.Variable("party"), DebitCredit.Debit, FlowAmountBinding.Variable("amount")),
            Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount"))));

        Assert.Empty(result.Errors);
        Assert.Contains(result.Warnings, w => w.Contains("[NEFT]"));
        Assert.Contains(result.Warnings, w => w.Contains("[inv-no]"));
    }

    [Fact]
    public void Validator_requires_two_legs_and_both_sides()
    {
        var oneLeg = Validate(SingleStep(
            Leg(FlowAccountBinding.Variable("party"), DebitCredit.Debit, FlowAmountBinding.Variable("amount"))));

        Assert.Contains(oneLeg.Errors, e => e.Contains("at least two legs"));
        Assert.Contains(oneLeg.Errors, e => e.Contains("at least one credit leg"));

        var bothDebits = Validate(SingleStep(
            Leg(FlowAccountBinding.Variable("party"), DebitCredit.Debit, FlowAmountBinding.Variable("amount")),
            Leg(FlowAccountBinding.Fixed(CashId), DebitCredit.Debit, FlowAmountBinding.Variable("amount"))));

        Assert.Contains(bothDebits.Errors, e => e.Contains("at least one credit leg"));
        Assert.DoesNotContain(bothDebits.Errors, e => e.Contains("at least two legs"));
    }

    [Fact]
    public void Validator_requires_used_variables_to_be_required()
    {
        var template = new FlowTemplate(
            Version: 1,
            Id: Guid.NewGuid(),
            Name: "Optional Used",
            Category: "Test",
            Description: null,
            Variables: new FlowVariable[]
            {
                new("inv-date", "Invoice Date", FlowVariableType.Date, true, null, null),
                new("party", "Party", FlowVariableType.Account, false, null, null),
                new("amount", "Amount", FlowVariableType.Money, false, null, null),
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

        var result = Validate(template);

        Assert.Contains(result.Errors, e => e.Contains("'party'") && e.Contains("must be required"));
        Assert.Contains(result.Errors, e => e.Contains("'amount'") && e.Contains("must be required"));
    }

    [Fact]
    public void Validator_rejects_inactive_group_and_unknown_fixed_accounts()
    {
        var inactive = Validate(SingleStep(
            Leg(FlowAccountBinding.Fixed(InactiveId), DebitCredit.Debit, FlowAmountBinding.Variable("amount")),
            Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount"))));
        Assert.Contains(inactive.Errors, e => e.Contains("inactive"));

        var group = Validate(SingleStep(
            Leg(FlowAccountBinding.Fixed(GroupId), DebitCredit.Debit, FlowAmountBinding.Variable("amount")),
            Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount"))));
        Assert.Contains(group.Errors, e => e.Contains("group"));

        var unknown = Validate(SingleStep(
            Leg(FlowAccountBinding.Fixed(Guid.NewGuid()), DebitCredit.Debit, FlowAmountBinding.Variable("amount")),
            Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount"))));
        Assert.Contains(unknown.Errors, e => e.Contains("does not exist"));
    }

    [Fact]
    public void Validator_rejects_non_positive_fixed_amount()
    {
        var zero = Validate(SingleStep(
            Leg(FlowAccountBinding.Variable("party"), DebitCredit.Debit, FlowAmountBinding.Fixed(0)),
            Leg(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Variable("amount"))));

        Assert.Contains(zero.Errors, e => e.Contains("fixed amount must be positive"));
    }

    [Fact]
    public void Validator_rejects_invalid_keys()
    {
        var template = FlowFixture.CashSale() with
        {
            Variables = FlowFixture.CashSale().Variables
                .Append(new FlowVariable("9bad", "Bad", FlowVariableType.Text, true, null, null))
                .ToArray()
        };

        var result = Validate(template);

        Assert.Contains(result.Errors, e => e.Contains("Variable key '9bad'"));
    }
}
