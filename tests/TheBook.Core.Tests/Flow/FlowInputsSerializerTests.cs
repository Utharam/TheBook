using System.Text.Json;
using System.Text.Json.Nodes;
using TheBook.Core.Flow;

namespace TheBook.Core.Tests;

/// <summary>
/// Pins the JSON shape stored in <c>flow_runs.inputs_json</c>: four typed
/// dictionaries, ISO dates, UUID strings, and integer minor units. Deserializing
/// an older or partial document must still yield usable empty dictionaries.
/// </summary>
public class FlowInputsSerializerTests
{
    [Fact]
    public void Serializes_all_four_input_dictionaries()
    {
        var inputs = FlowFixture.CashSaleInputs(party: FlowFixture.CashId, amountMinor: 123456);

        var json = FlowInputsSerializer.Serialize(inputs);
        var root = Assert.IsType<JsonObject>(JsonNode.Parse(json));

        Assert.Equal(FlowFixture.CashId.ToString(), root["accounts"]!["party"]!.GetValue<string>());
        Assert.Equal("INV-001", root["texts"]!["inv-no"]!.GetValue<string>());
        Assert.Equal("2026-04-05", root["dates"]!["inv-date"]!.GetValue<string>());
        Assert.Equal(123456L, root["moneyMinor"]!["amount"]!.GetValue<long>());
        Assert.DoesNotContain("\"amount\":1.23456", json);
    }

    [Fact]
    public void Round_trips_every_input_type()
    {
        var inputs = FlowFixture.CashSaleInputs(party: FlowFixture.CashId, amountMinor: 98765);

        var back = FlowInputsSerializer.Deserialize(FlowInputsSerializer.Serialize(inputs));

        Assert.Equal(inputs.Accounts, back.Accounts);
        Assert.Equal(inputs.Texts, back.Texts);
        Assert.Equal(inputs.Dates, back.Dates);
        Assert.Equal(inputs.MoneyMinor, back.MoneyMinor);
    }

    [Fact]
    public void Partial_document_yields_empty_dictionaries()
    {
        var back = FlowInputsSerializer.Deserialize(
            """{"texts":{"inv-no":"INV-9"},"moneyMinor":{"amount":42}}""");

        Assert.Empty(back.Accounts);
        Assert.Equal("INV-9", back.Texts["inv-no"]);
        Assert.Empty(back.Dates);
        Assert.Equal(42, back.MoneyMinor["amount"]);
    }

    [Fact]
    public void Empty_object_is_valid_empty_inputs()
    {
        var back = FlowInputsSerializer.Deserialize("{}");

        Assert.Empty(back.Accounts);
        Assert.Empty(back.Texts);
        Assert.Empty(back.Dates);
        Assert.Empty(back.MoneyMinor);
    }
}
