namespace TheBook.Core.Tests;

public sealed class BookFeaturesTests
{
    [Fact]
    public void Defaults_match_design()
    {
        var features = new BookFeatures();

        Assert.True(features.SalesPurchaseEnabled);
        Assert.False(features.FxEnabled);
        Assert.False(features.CostCentresEnabled);
        Assert.False(features.BillByBillEnabled);
        Assert.Null(features.FxGainLossAccountId);
        Assert.Equal(features, BookFeatures.Default);
    }

    [Fact]
    public void Feature_keys_match_stored_names()
    {
        Assert.Equal("sales_purchase_enabled", BookFeatureKeys.SalesPurchaseEnabled);
        Assert.Equal("fx_enabled", BookFeatureKeys.FxEnabled);
        Assert.Equal("cost_centres_enabled", BookFeatureKeys.CostCentresEnabled);
        Assert.Equal("bill_by_bill_enabled", BookFeatureKeys.BillByBillEnabled);
        Assert.Equal("fx_gain_loss_account_id", BookFeatureKeys.FxGainLossAccountId);
        Assert.Equal(5, BookFeatureKeys.All.Count);
    }

    [Fact]
    public void Records_compare_by_value_and_support_with()
    {
        var accountId = Guid.NewGuid();
        var first = new BookFeatures(FxEnabled: true, FxGainLossAccountId: accountId);
        var second = new BookFeatures(FxEnabled: true, FxGainLossAccountId: accountId);
        var different = second with { FxEnabled = false };

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, different);
        Assert.Equal(accountId, first.FxGainLossAccountId);
        Assert.Equal(accountId, different.FxGainLossAccountId);
        Assert.Null(BookFeatures.Default.FxGainLossAccountId);
    }

    [Fact]
    public void Json_values_serialize_known_keys_and_round_trip()
    {
        var accountId = Guid.NewGuid();
        var features = new BookFeatures(
            SalesPurchaseEnabled: false,
            FxEnabled: true,
            CostCentresEnabled: true,
            BillByBillEnabled: true,
            FxGainLossAccountId: accountId);

        var values = features.ToJsonValues();

        Assert.Equal("false", values[BookFeatureKeys.SalesPurchaseEnabled]);
        Assert.Equal("true", values[BookFeatureKeys.FxEnabled]);
        Assert.Equal("true", values[BookFeatureKeys.CostCentresEnabled]);
        Assert.Equal("true", values[BookFeatureKeys.BillByBillEnabled]);
        Assert.Equal($"\"{accountId}\"", values[BookFeatureKeys.FxGainLossAccountId]);

        var restored = BookFeatures.FromJsonValues(values);
        Assert.Equal(features, restored);
    }

    [Fact]
    public void Default_json_values_use_null_for_optional_account()
    {
        var values = BookFeatures.Default.ToJsonValues();

        Assert.Equal("true", values[BookFeatureKeys.SalesPurchaseEnabled]);
        Assert.Equal("false", values[BookFeatureKeys.FxEnabled]);
        Assert.Equal("false", values[BookFeatureKeys.CostCentresEnabled]);
        Assert.Equal("false", values[BookFeatureKeys.BillByBillEnabled]);
        Assert.Equal("null", values[BookFeatureKeys.FxGainLossAccountId]);
        Assert.Equal(BookFeatures.Default, BookFeatures.FromJsonValues(values));
    }

    [Fact]
    public void From_json_values_merges_missing_keys_and_ignores_bad_values()
    {
        var values = new Dictionary<string, string>
        {
            [BookFeatureKeys.FxEnabled] = "true",
            [BookFeatureKeys.SalesPurchaseEnabled] = "not-json",
            [BookFeatureKeys.FxGainLossAccountId] = "\"not-a-guid\"",
            ["unknown_key"] = "true",
        };

        var features = BookFeatures.FromJsonValues(values);

        Assert.True(features.FxEnabled);
        Assert.True(features.SalesPurchaseEnabled);
        Assert.False(features.CostCentresEnabled);
        Assert.False(features.BillByBillEnabled);
        Assert.Null(features.FxGainLossAccountId);
    }

    [Fact]
    public void From_json_values_ignores_wrong_json_types()
    {
        var values = new Dictionary<string, string>
        {
            [BookFeatureKeys.FxEnabled] = "1",
            [BookFeatureKeys.FxGainLossAccountId] = "42",
        };

        var features = BookFeatures.FromJsonValues(values);

        Assert.Equal(BookFeatures.Default, features);
    }
}
