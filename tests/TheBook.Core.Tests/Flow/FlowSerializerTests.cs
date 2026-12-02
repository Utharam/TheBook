using System.Text.Json;
using System.Text.Json.Nodes;
using TheBook.Core;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

public class FlowSerializerTests
{
    private static Guid CashId => FlowFixture.CashId;
    private static Guid SalesId => FlowFixture.SalesId;

    [Fact]
    public void Serializer_round_trips_cash_sale()
    {
        var json = FlowFixture.CashSaleJson();

        var template = FlowTemplateSerializer.Deserialize(json);

        Assert.Equal("Cash Sale", template.Name);
        Assert.Equal(2, template.Steps.Count);
        var roundTripped = FlowTemplateSerializer.Serialize(template);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(roundTripped)));
    }

    [Fact]
    public void Serializer_emits_version_first_and_camel_case()
    {
        var json = FlowTemplateSerializer.Serialize(FlowFixture.CashSale());

        var root = Assert.IsType<JsonObject>(JsonNode.Parse(json));
        Assert.Equal("version", root.First().Key);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(FlowFixture.CashSaleJson()), root));
    }

    [Fact]
    public void Fixed_amount_uses_minor_units()
    {
        var template = SingleStepFixedAmount(12345);

        var json = FlowTemplateSerializer.Serialize(template);

        Assert.Contains("\"minorUnits\":12345", json);
        var root = JsonNode.Parse(json)!;
        var amount = root["steps"]![0]!["lines"]![0]!["amount"]!;
        Assert.Equal("fixed", amount["kind"]!.GetValue<string>());
        Assert.Equal(12345L, amount["minorUnits"]!.GetValue<long>());

        var roundTripped = FlowTemplateSerializer.Serialize(FlowTemplateSerializer.Deserialize(json));
        Assert.True(JsonNode.DeepEquals(root, JsonNode.Parse(roundTripped)));
    }

    [Fact]
    public void FlowInputsSerializer_round_trips()
    {
        var inputs = FlowFixture.CashSaleInputs(party: CashId, amountMinor: 100000);

        var json = FlowInputsSerializer.Serialize(inputs);

        var root = Assert.IsType<JsonObject>(JsonNode.Parse(json));
        Assert.Equal(CashId.ToString(), root["accounts"]!["party"]!.GetValue<string>());
        Assert.Equal("INV-001", root["texts"]!["inv-no"]!.GetValue<string>());
        Assert.Equal("2026-04-05", root["dates"]!["inv-date"]!.GetValue<string>());
        Assert.Equal(100000L, root["moneyMinor"]!["amount"]!.GetValue<long>());

        var back = FlowInputsSerializer.Deserialize(json);
        Assert.Equal(inputs.Accounts, back.Accounts);
        Assert.Equal(inputs.Texts, back.Texts);
        Assert.Equal(inputs.Dates, back.Dates);
        Assert.Equal(inputs.MoneyMinor, back.MoneyMinor);
    }

    [Fact]
    public void Serializer_rejects_missing_step_type()
    {
        var root = JsonNode.Parse(FlowFixture.CashSaleJson())!;
        root["steps"]![0]!.AsObject().Remove("type");

        Assert.Throws<JsonException>(() => FlowTemplateSerializer.Deserialize(root.ToJsonString()));
    }

    [Fact]
    public void Serializer_rejects_missing_line_side()
    {
        var root = JsonNode.Parse(FlowFixture.CashSaleJson())!;
        root["steps"]![0]!["lines"]![0]!.AsObject().Remove("side");

        Assert.Throws<JsonException>(() => FlowTemplateSerializer.Deserialize(root.ToJsonString()));
    }

    [Fact]
    public void Serializer_rejects_unknown_step_property()
    {
        var root = JsonNode.Parse(FlowFixture.CashSaleJson())!;
        root["steps"]![0]!["bogus"] = JsonValue.Create(true);

        Assert.Throws<JsonException>(() => FlowTemplateSerializer.Deserialize(root.ToJsonString()));
    }

    [Fact]
    public void Serializer_rejects_numeric_enum_values()
    {
        var root = JsonNode.Parse(FlowFixture.CashSaleJson())!;
        root["steps"]![0]!["type"] = JsonValue.Create(0);

        Assert.Throws<JsonException>(() => FlowTemplateSerializer.Deserialize(root.ToJsonString()));
    }

    private static FlowTemplate SingleStepFixedAmount(long minorUnits) => new(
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
            new(VoucherType.Journal, new FlowDateBinding("inv-date"), null, null,
                new FlowLine[]
                {
                    new(FlowAccountBinding.Fixed(CashId), DebitCredit.Debit, FlowAmountBinding.Fixed(minorUnits), null),
                    new(FlowAccountBinding.Fixed(SalesId), DebitCredit.Credit, FlowAmountBinding.Fixed(minorUnits), null),
                }),
        },
        IsActive: true);
}
