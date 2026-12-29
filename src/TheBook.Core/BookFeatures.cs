using System.Text.Json;

namespace TheBook.Core;

/// <summary>
/// Stable keys stored in the <c>book_features</c> table. Never rename a stored
/// key; add new constants for new features.
/// </summary>
public static class BookFeatureKeys
{
    public const string SalesPurchaseEnabled = "sales_purchase_enabled";
    public const string FxEnabled = "fx_enabled";
    public const string CostCentresEnabled = "cost_centres_enabled";
    public const string BillByBillEnabled = "bill_by_bill_enabled";
    public const string FxGainLossAccountId = "fx_gain_loss_account_id";

    /// <summary>Every known feature key in deterministic storage order.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        SalesPurchaseEnabled,
        FxEnabled,
        CostCentresEnabled,
        BillByBillEnabled,
        FxGainLossAccountId,
    ];
}

/// <summary>
/// Per-book feature flags (F11). Flags are hide-only: turning one off never
/// deletes existing data or changes ledger balances, and historical vouchers
/// remain readable and reversible.
/// </summary>
public sealed record BookFeatures(
    bool SalesPurchaseEnabled = true,
    bool FxEnabled = false,
    bool CostCentresEnabled = false,
    bool BillByBillEnabled = false,
    Guid? FxGainLossAccountId = null)
{
    /// <summary>Safe defaults used when a key is absent from the book.</summary>
    public static BookFeatures Default { get; } = new();

    /// <summary>
    /// Serializes every known feature key to its canonical JSON value. Booleans
    /// are stored as JSON booleans, the optional account id as a JSON string or
    /// <c>null</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> ToJsonValues() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BookFeatureKeys.SalesPurchaseEnabled] = JsonSerializer.Serialize(SalesPurchaseEnabled),
            [BookFeatureKeys.FxEnabled] = JsonSerializer.Serialize(FxEnabled),
            [BookFeatureKeys.CostCentresEnabled] = JsonSerializer.Serialize(CostCentresEnabled),
            [BookFeatureKeys.BillByBillEnabled] = JsonSerializer.Serialize(BillByBillEnabled),
            [BookFeatureKeys.FxGainLossAccountId] = JsonSerializer.Serialize(FxGainLossAccountId),
        };

    /// <summary>
    /// Builds effective features from stored JSON values, falling back to
    /// <see cref="Default"/> for missing keys and ignoring unknown keys or
    /// malformed values.
    /// </summary>
    public static BookFeatures FromJsonValues(IEnumerable<KeyValuePair<string, string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var result = Default;
        foreach (var pair in values)
        {
            if (string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(pair.Value);
                var root = document.RootElement;
                switch (pair.Key)
                {
                    case BookFeatureKeys.SalesPurchaseEnabled
                        when root.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        result = result with { SalesPurchaseEnabled = root.GetBoolean() };
                        break;
                    case BookFeatureKeys.FxEnabled
                        when root.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        result = result with { FxEnabled = root.GetBoolean() };
                        break;
                    case BookFeatureKeys.CostCentresEnabled
                        when root.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        result = result with { CostCentresEnabled = root.GetBoolean() };
                        break;
                    case BookFeatureKeys.BillByBillEnabled
                        when root.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        result = result with { BillByBillEnabled = root.GetBoolean() };
                        break;
                    case BookFeatureKeys.FxGainLossAccountId:
                        if (root.ValueKind == JsonValueKind.Null)
                        {
                            result = result with { FxGainLossAccountId = null };
                        }
                        else if (root.ValueKind == JsonValueKind.String
                                 && Guid.TryParse(root.GetString(), out var accountId))
                        {
                            result = result with { FxGainLossAccountId = accountId };
                        }

                        break;
                }
            }
            catch (JsonException)
            {
                // Malformed stored JSON falls back to the safe default for that key.
            }
        }

        return result;
    }
}
